import { useEffect, useRef, useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { formatTag } from '../../lib/datum'
import { feldwert } from '../../lib/format'
import { messtext } from '../../lib/messprotokoll'
import { leseAblage, merkeAblage } from '../../lib/geraet'
import { zeitpunkt } from '../../lib/protokoll'
import { bestaetige } from '../../lib/rueckfrage'
import {
  HALTERZUSTAND, MELDEGRUND, MESSQUELLE, ablagevorschlag, bereiche, entlade, freiePlaetze, getHalter, getMagazin, getMagazine, groesse, halteretikettUrl, liesMass, messe, messwert, meldeWerkzeug, nimmHalterZurueck, orttext, quellvorschlag, resttext, setzeEin, setzeFest, teilangabe, trageEin,
  type Entladeziel, type Halter, type Magazin, type Magazinzeile, type Meldegrund, type Messquelle,
} from '../../lib/ruesten'
import { STANDGROESSE, lies, type Bezug } from '../../lib/werkzeuge'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { Messwerte, Teilewahl, Wahlfeld, Zahlfeld, orteintraege, useOrte } from './Ruestfelder'
import { uebrige, useSenden } from './useSenden'
import { Zusammenbau, type Scanfang } from './Zusammenbau'

export type Halterschritt = 'haupt' | 'einsetzen' | 'entladen' | 'melden' | 'platte' | 'messen' | 'bauen'
export type Gebucht = (h: Halter, text: string, was: 'eingesetzt' | 'sonst') => void
/** Wofür gerüstet wird: belegt Maschine und Platz vor. `statt`: Das Werkzeug steht nicht in der Liste; diese kann es ersetzen, sonst leer. */
export interface Ruestziel { arbeitsplatz: string; platz: number | null; statt: readonly { nummer: string; bezeichnung: string; platz: number | null }[]; stattFuer: string }

/** Ein Halter mit dem Werkzeug darin: Zustand und Maße groß, darunter, was man damit tun kann. Gemeinsam für WZ25, WZ27 und WZ31. */
export function Halterkarte({ h, bezug, maschine, ziel = null, start = 'haupt', fangRef, zurueckText, onGebucht, onStand, onOeffne, onZurueck }: {
  h: Halter
  bezug: Bezug | null
  /** Arbeitsplatz dieses Geräts. */
  maschine: string
  ziel?: Ruestziel | null
  start?: Halterschritt
  fangRef: Scanfang
  zurueckText: string
  onGebucht: Gebucht
  /** Jemand anderes war schneller: neuer Stand, ohne dass etwas gebucht wurde. */
  onStand: (h: Halter) => void
  onOeffne: (kennzeichen: string) => void
  onZurueck: () => void
}) {
  const darf = useDarf()
  const buchen = darf('werkzeuge.ruesten.buchen')
  const [schritt, setSchritt] = useState<Halterschritt>(buchen ? start : 'haupt')
  const [meldung, setMeldung] = useState<string | null>(null)
  const { laeuft, fehler, warnung, sende } = useSenden()
  const karte = useRef<HTMLElement>(null)
  useEffect(() => { karte.current?.querySelector<HTMLElement>('[data-startfokus]')?.focus() }, [schritt])

  const zeige = (s: Halterschritt) => { setMeldung(null); setSchritt(s) }
  const gebucht = (text: string, was: 'eingesetzt' | 'sonst' = 'sonst') => (neu: Halter) => { zeige('haupt'); onGebucht(neu, text, was) }
  const lade = () => { getHalter(h.kennzeichen).then(onStand, () => undefined) }
  /** Bei 409 hat jemand anderes gebucht: Der neue Stand steht da, die Meldung bleibt. */
  const abgelehnt = (e: unknown) => { if (e instanceof ApiError && e.status === 409) lade() }
  const melde = (grund: Meldegrund, teile: readonly ReturnType<typeof teilangabe>[] = []) =>
    void sende({ k: h.kennzeichen, grund, teile }, (schluessel) => meldeWerkzeug(h.kennzeichen, { schluessel, version: h.version, grund, teile, bezug }), gebucht(`${h.kennzeichen}: ${MELDEGRUND[grund].fertig}.`), abgelehnt)
  const letzte = h.verlauf.find((b) => b.zuruecknehmbar)
  const zurueck = async () => {
    if (!letzte || !(await bestaetige({ titel: `„${letzte.artText}“ zurücknehmen?`, text: `${h.kennzeichen} steht danach wie davor, auch der Bestand im Schrank. Beide Zeilen bleiben im Verlauf.`, aktion: 'Zurücknehmen', ton: 'normal' }))) return
    await sende({ k: h.kennzeichen, zurueck: letzte.id }, (schluessel) => nimmHalterZurueck(h.kennzeichen, { schluessel, bewegung: letzte.id }), gebucht(`${h.kennzeichen}: „${letzte.artText}“ zurückgenommen.`), abgelehnt)
  }
  const fest = async (an: boolean) => { try { onStand(await setzeFest(h.kennzeichen, an)) } catch (e) { setMeldung(fehlertext(e)) } }
  const montiert = h.zustand !== 'Zerlegt'
  const knopf = (text: string, tun: () => void, haupt = false) => <button key={text} type="button" className={`tw-btn tw-rm-knopf${haupt ? ' tw-btn-emphasized tw-rm-haupt' : ''}`} data-startfokus={haupt || undefined} disabled={laeuft} onClick={tun}>{text}</button>
  const sonst = meldung ?? uebrige(fehler)
  return (
    <section ref={karte} className="tw-card tw-rm-karte" aria-labelledby="rz-titel">
      <div className="tw-rm-kopf">
        <div>
          <h2 id="rz-titel" className="tw-rm-titel">{h.komplettwerkzeug ? `${h.komplettwerkzeug} ${h.bezeichnung ?? ''}`.trim() : 'Leerer Halter'}</h2>
          <p><span className="tw-mono">{h.kennzeichen}</span>{montiert ? ` · ${orttext(h)}` : ''}</p>
        </div>
        <StatusBadge tone={HALTERZUSTAND[h.zustand].tone}>{HALTERZUSTAND[h.zustand].text}</StatusBadge>
      </div>
      {montiert && schritt !== 'messen' ? <Messwerte h={h} /> : null}
      {montiert && h.gemessenAm && schritt === 'haupt' ? <p className="tw-rz-hinweis" data-tag>{`Gemessen ${h.messquelle ? `${MESSQUELLE[h.messquelle]} ` : ''}am ${formatTag(h.gemessenAm)}${h.restAm ? `, Reststand vom ${formatTag(h.restAm)}` : ''}`}</p> : null}
      {h.gesperrt ? <MessageStrip tone="warning" title={`${h.komplettwerkzeug ?? ''} wird nicht mehr verwendet.`}>Es lässt sich nicht mehr einsetzen.</MessageStrip> : null}
      {schritt === 'haupt' ? (
        <>
          {sonst ? <MessageStrip tone="negative" title="Nicht gebucht.">{sonst}</MessageStrip> : null}
          {h.naechstes ? <MessageStrip tone="information" title={`Als Nächstes: ${h.naechstes.kennzeichen}`} actions={<button type="button" className="tw-btn tw-rm-knopf" onClick={() => h.naechstes && onOeffne(h.naechstes.kennzeichen)}>Öffnen</button>}>{`Gleiches Werkzeug, ${orttext(h.naechstes)}, ${resttext(h.naechstes)}.`}</MessageStrip>
            : h.zustand === 'Verschlissen' ? <MessageStrip tone="warning" title="Kein gleiches Werkzeug bereit.">Bitte ein neues zusammenbauen.</MessageStrip> : null}
          {h.zustand === 'InMaschine' && !h.eingetragen ? <MessageStrip tone="warning">Länge und Radius sind noch nicht als in der Steuerung eingetragen bestätigt.</MessageStrip> : null}
          {buchen ? (
            <div className="tw-rm-knoepfe" role="group" aria-label="Was tun?">
              {h.zustand === 'Zerlegt' ? knopf('Zusammenbauen', () => zeige('bauen'), true) : null}
              {h.zustand === 'Bereit' && !h.gesperrt ? knopf('In die Maschine einsetzen', () => zeige('einsetzen'), true) : null}
              {h.zustand === 'InMaschine' && !h.eingetragen ? knopf('In Steuerung eingetragen', () => void sende({ k: h.kennzeichen, eingetragen: h.version }, (schluessel) => trageEin(h.kennzeichen, { schluessel, version: h.version }), gebucht(`${h.kennzeichen}: in der Steuerung eingetragen.`), abgelehnt), true) : null}
              {h.zustand === 'Verschlissen' ? knopf('Entladen', () => zeige('entladen'), true) : null}
              {montiert && (h.zustand !== 'Verschlissen' || h.platten.length > 0) ? knopf(h.zustand === 'Verschlissen' ? 'Platte gewechselt oder gedreht' : 'Verschleiß oder Bruch', () => zeige('melden')) : null}
              {h.zustand === 'InMaschine' || h.zustand === 'Bereit' ? knopf(h.zustand === 'Bereit' ? 'Weglegen oder zerlegen' : 'Entladen', () => zeige('entladen')) : null}
              {h.zustand === 'InMaschine' || h.zustand === 'Bereit' ? knopf('Messen', () => zeige('messen')) : null}
              {h.zustand === 'InMaschine' && !h.gesperrt ? knopf('Umsetzen', () => zeige('einsetzen')) : null}
            </div>
          ) : null}
          {h.zustand === 'InMaschine' && buchen ? <label className="tw-check tw-rz-fest"><input type="checkbox" checked={h.fest} onChange={(e) => void fest(e.target.checked)} />Bleibt immer in der Maschine, nie zum Entladen vorschlagen</label> : null}
          {letzte && buchen ? <p className="tw-rz-letzte"><span data-tag>{`Zuletzt: ${letzte.artText}, ${zeitpunkt(letzte.zeit)}`}</span> <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => void zurueck()}>Zurücknehmen</button></p> : null}
          <div className="tw-rm-knoepfe"><a className="tw-btn tw-rm-knopf" href={halteretikettUrl(h.kennzeichen)} target="_blank" rel="noreferrer">Etikett drucken</a><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>{zurueckText}</button></div>
          <Einzelheiten h={h} />
        </>
      ) : schritt === 'bauen' ? <Zusammenbau typ={null} kennzeichen={h.kennzeichen} bezug={bezug} fangRef={fangRef} onZurueck={() => zeige('haupt')} onFertig={gebucht(`${h.kennzeichen} ist zusammengebaut.`)} />
        : schritt === 'einsetzen' ? <Einsetzen h={h} bezug={bezug} maschine={maschine} ziel={ziel} abgelehnt={abgelehnt} onMessen={() => zeige('messen')} onZurueck={() => (ziel ? onZurueck() : zeige('haupt'))} onFertig={(neu) => gebucht(`${neu.kennzeichen} steckt in ${orttext(neu)}.`, 'eingesetzt')(neu)} />
        : schritt === 'entladen' ? <Entladen h={h} bezug={bezug} abgelehnt={abgelehnt} onZurueck={() => zeige('haupt')} onFertig={(neu) => gebucht(neu.zustand === 'Zerlegt' ? `${neu.kennzeichen} ist entladen und leer.` : `${neu.kennzeichen} liegt jetzt in ${orttext(neu)}.`)(neu)} />
        : schritt === 'messen' ? <Messen h={h} abgelehnt={abgelehnt} onZurueck={() => zeige('haupt')} onFertig={(neu) => { gebucht(`${h.kennzeichen}: Messwerte gesichert.`)(neu); if (ziel && neu.zustand === 'Bereit') setSchritt('einsetzen') }} />
        : schritt === 'platte' ? <Plattenwechsel h={h} fehler={fehler} laeuft={laeuft} onZurueck={() => zeige('melden')} onWahl={(teile) => melde('PlatteGewechselt', teile)} />
        : (
          <div className="tw-rm-form" role="group" aria-label="Melden">
            {sonst || warnung ? <MessageStrip tone="negative" title="Nicht gemeldet.">{sonst || warnung}</MessageStrip> : null}
            <p className="tw-rm-frage">Was ist passiert?</p>
            <div className="tw-rm-knoepfe">
              {h.zustand === 'Verschlissen' ? null : (['Bruch', 'Verschlissen'] as const).map((g) => knopf(MELDEGRUND[g].text, () => melde(g)))}
              {h.platten.length > 0 ? <>{knopf(MELDEGRUND.SchneideGedreht.text, () => melde('SchneideGedreht'))}{knopf(MELDEGRUND.PlatteGewechselt.text, () => zeige('platte'))}</> : null}
              <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={() => zeige('haupt')}>Zurück</button>
            </div>
          </div>
        )}
    </section>
  )
}

interface Schrittangaben { h: Halter; abgelehnt: (e: unknown) => void; onFertig: (h: Halter) => void; onZurueck: () => void }
const Zurueck = ({ onClick }: { onClick: () => void }) => <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onClick}>Zurück</button>
const KEINES = '-'

/** In die Maschine: Platz vorbelegt, Länge und Radius stehen darüber zum Abtippen in die Steuerung. */
function Einsetzen({ h, bezug, maschine, ziel, abgelehnt, onMessen, onFertig, onZurueck }: Schrittangaben & { bezug: Bezug | null; maschine: string; ziel: Ruestziel | null; onMessen: () => void }) {
  const [magazine, setMagazine] = useState<readonly Magazinzeile[] | null>(null)
  const [wahl, setWahl] = useState(ziel?.arbeitsplatz ?? h.arbeitsplatz ?? maschine)
  const [magazin, setMagazin] = useState<Magazin | null>(null)
  const [platz, setPlatz] = useState<string | null>(ziel?.platz ? String(ziel.platz) : null)
  const fremd = ziel !== null && ziel.statt.length > 0
  const [statt, setStatt] = useState('')
  const { laeuft, fehler, setzeFehler, sende } = useSenden()
  // Ein Gerät, dessen Arbeitsplatz kein Magazin hat, wählt nichts vor; gibt es nur eine Maschine, ist sie es.
  const arbeitsplatz = magazine === null || magazine.some((m) => m.arbeitsplatz === wahl) ? wahl : magazine.length === 1 ? magazine[0]?.arbeitsplatz ?? '' : ''
  useEffect(() => {
    const ctrl = new AbortController()
    getMagazine(ctrl.signal).then(setMagazine, () => undefined)
    return () => ctrl.abort()
  }, [])
  useEffect(() => {
    if (!arbeitsplatz) return
    const ctrl = new AbortController()
    getMagazin(arbeitsplatz, ctrl.signal).then(setMagazin, () => undefined)
    return () => ctrl.abort()
  }, [arbeitsplatz])
  const frei = magazin?.arbeitsplatz === arbeitsplatz ? freiePlaetze(magazin) : []
  const platztext = platz ?? (frei[0] === undefined ? '' : String(frei[0]))
  const setze = (eingetragen: boolean) => {
    const falsch: Record<string, string> = {}
    const n = lies(platztext, 'platz', falsch, true)
    if (n === null && !falsch.platz) falsch.platz = 'Bitte den Platz eintippen.'
    if (!arbeitsplatz) falsch.arbeitsplatz = 'Bitte die Maschine wählen.'
    if (fremd && !statt) falsch.statt = 'Bitte antippen, welches es ersetzt.'
    if (n === null || Object.keys(falsch).length > 0) { setzeFehler(falsch); return }
    const inhalt = { arbeitsplatz, platz: n, eingetragen, statt: statt && statt !== KEINES ? statt : null, stattFuer: statt && statt !== KEINES ? ziel?.stattFuer ?? null : null, bezug }
    void sende({ k: h.kennzeichen, ...inhalt }, (schluessel) => setzeEin(h.kennzeichen, { ...inhalt, schluessel, version: h.version }), onFertig, abgelehnt)
  }
  const gemessen = h.laengeMm !== null || h.radiusMm !== null
  const sonst = uebrige(fehler, 'platz', 'arbeitsplatz', 'statt')
  return (
    <form className="tw-rm-form" aria-label="Einsetzen" noValidate onSubmit={(e) => { e.preventDefault(); setze(gemessen) }}>
      {sonst ? <MessageStrip tone="negative" title="Nicht eingesetzt.">{sonst}</MessageStrip> : null}
      {gemessen ? null : <MessageStrip tone="warning" title="Noch nicht gemessen." actions={<button type="button" className="tw-btn tw-rm-knopf" onClick={onMessen}>Messen</button>}>Jetzt eintragen, oder nach dem Einsetzen in der Maschine messen.</MessageStrip>}
      {magazine?.length === 0 ? <MessageStrip tone="warning" title="Noch kein Magazin eingerichtet.">Die Arbeitsvorbereitung legt es unter „Werkzeugmagazin“ (WZ27) an.</MessageStrip> : null}
      {fremd ? (
        <fieldset className="tw-rm-toepfe tw-rz-ziele"><legend>{`${h.komplettwerkzeug ?? ''} steht nicht in der Werkzeugliste. Welches ersetzt es?`}</legend>
          {[...ziel.statt, { nummer: KEINES, bezeichnung: 'Keines, es kommt dazu', platz: null }].map((s) => <label key={s.nummer} className="tw-rm-topf"><input type="radio" name="rz-statt" checked={statt === s.nummer} onChange={() => { setStatt(s.nummer); setPlatz(s.platz === null ? null : String(s.platz)); setzeFehler({}) }} />{s.nummer === KEINES ? s.bezeichnung : `${s.nummer} ${s.bezeichnung}`}</label>)}
          {fehler.statt ? <p className="tw-msg-error" role="alert">{fehler.statt}</p> : null}
        </fieldset>
      ) : null}
      <div className="tw-rm-mengen">
        {ziel ? null : <Wahlfeld id="rz-maschine" label="Maschine" wert={arbeitsplatz} onWert={(w) => { setWahl(w); setPlatz(null); setzeFehler({}) }} eintraege={(magazine ?? []).map((m) => ({ wert: m.arbeitsplatz, text: `${m.arbeitsplatz} ${m.bezeichnung ?? ''}`.trim() }))} fehler={fehler.arbeitsplatz} />}
        <Zahlfeld id="rz-platz" label={ziel ? `Platz in ${arbeitsplatz}` : 'Platz'} wert={platztext} onWert={(w) => { setPlatz(w); setzeFehler({}) }} hinweis={frei.length > 0 ? `Frei: ${bereiche(frei)}` : magazin?.arbeitsplatz === arbeitsplatz && magazin.plaetze !== null ? 'Kein Platz frei' : undefined} fehler={fehler.platz} />
      </div>
      <div className="tw-rm-knoepfe">
        {gemessen ? <button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" data-startfokus disabled={laeuft}>Eingesetzt und in Steuerung eingetragen</button> : null}
        <button type={gemessen ? 'button' : 'submit'} className={`tw-btn tw-rm-knopf${gemessen ? '' : ' tw-btn-emphasized tw-rm-haupt'}`} data-startfokus={gemessen ? undefined : true} disabled={laeuft} onClick={gemessen ? () => setze(false) : undefined}>{gemessen ? 'Nur eingesetzt' : 'Eingesetzt'}</button>
        {ziel && h.zustand === 'Bereit' ? <a className="tw-btn tw-rm-knopf" href={halteretikettUrl(h.kennzeichen)} target="_blank" rel="noreferrer">Etikett drucken</a> : null}
        <Zurueck onClick={onZurueck} />
      </div>
    </form>
  )
}

const ZIELE: readonly { wert: Entladeziel; text: string }[] = [{ wert: 'Bereit', text: 'Bleibt zusammen, weglegen' }, { wert: 'Zerlegen', text: 'Zerlegen, Teile zurück' }, { wert: 'ZumSchleifen', text: 'Schneide zum Schleifen' }, { wert: 'Schrott', text: 'Schneide in den Schrott' }]

/** Zurück in den Schrank: vorbelegt nach Reststand, und die Teile dahin, wo sie herkamen. */
function Entladen({ h, bezug, abgelehnt, onFertig, onZurueck }: Schrittangaben & { bezug: Bezug | null }) {
  const [ziel, setZiel] = useState<Entladeziel>(h.vorschlag)
  const [ort, setOrt] = useState('')
  const [teilorte, setTeilorte] = useState<Readonly<Record<string, string>>>(() => Object.fromEntries(h.teile.map((t) => [t.komponente, t.rueckort ?? ''])))
  const { orte, fehler: ortefehler } = useOrte()
  const { laeuft, fehler, setzeFehler, sende } = useSenden()
  const ganz = ziel === 'Bereit'
  const liegt = ort || (h.zustand === 'Bereit' ? '' : ablagevorschlag(orte ?? [], leseAblage()))
  const eintraege = orteintraege(orte)
  const verbraucht = h.zustand === 'Verschlissen'
  const buche = () => {
    const falsch: Record<string, string> = {}
    if (ganz && !liegt) falsch.lagerortId = 'Bitte wählen, wohin es gelegt wird.'
    if (!ganz) for (const t of h.teile) if (!teilorte[t.komponente]) falsch[`teil.${t.komponente}`] = 'Bitte wählen, wohin es kommt.'
    if (Object.keys(falsch).length > 0) { setzeFehler(falsch); return }
    const inhalt = { ziel, lagerortId: ganz ? liegt : null, teile: ganz ? [] : h.teile.map((t) => ({ komponente: t.komponente, lagerortId: teilorte[t.komponente] ?? null, zustand: null })), bezug }
    void sende({ k: h.kennzeichen, ...inhalt }, (schluessel) => entlade(h.kennzeichen, { ...inhalt, schluessel, version: h.version }), (neu) => { if (ganz) merkeAblage(liegt); onFertig(neu) }, abgelehnt)
  }
  const wohin = (schneidet: boolean) => (schneidet && ziel === 'ZumSchleifen' ? 'zum Schleifen' : schneidet && ziel === 'Schrott' ? 'Schrott' : 'gebraucht')
  const sonst = uebrige(fehler, 'lagerortId', ...h.teile.map((t) => `teil.${t.komponente}`))
  return (
    <form className="tw-rm-form" aria-label="Entladen" noValidate onSubmit={(e) => { e.preventDefault(); buche() }}>
      {sonst || ortefehler ? <MessageStrip tone="negative" title={sonst ? 'Nicht gebucht.' : undefined}>{sonst || ortefehler}</MessageStrip> : null}
      <fieldset className="tw-rm-toepfe tw-rz-ziele"><legend>Was passiert mit dem Werkzeug?</legend>
        {ZIELE.filter((z) => !(verbraucht && z.wert === 'Bereit')).map((z) => <label key={z.wert} className="tw-rm-topf"><input type="radio" name="rz-ziel" checked={ziel === z.wert} onChange={() => { setZiel(z.wert); setzeFehler({}) }} />{z.text}</label>)}
      </fieldset>
      {ganz ? <Wahlfeld id="rz-ort" label="Wohin legen?" filter wert={liegt} onWert={(w) => { setOrt(w); setzeFehler({}) }} eintraege={eintraege} fehler={fehler.lagerortId} />
        : (
          <ul className="tw-list-plain tw-rz-teile" aria-label="Teile">
            {h.teile.map((t) => <li key={t.komponente}><Wahlfeld id={`rz-ort-${t.komponente}`} label={`${t.menge > 1 ? `${t.menge} × ` : ''}${t.bezeichnung} (${wohin(t.schneidet)})`} hinweis={t.komponente} filter wert={teilorte[t.komponente] ?? ''} onWert={(w) => { setTeilorte((x) => ({ ...x, [t.komponente]: w })); setzeFehler({}) }} eintraege={eintraege} fehler={fehler[`teil.${t.komponente}`]} /></li>)}
          </ul>
        )}
      <div className="tw-rm-knoepfe"><button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" data-startfokus disabled={laeuft}>{ganz ? 'Weggelegt' : 'Zerlegt und weggelegt'}</button><Zurueck onClick={onZurueck} /></div>
    </form>
  )
}

function Messen({ h, abgelehnt, onFertig, onZurueck }: Schrittangaben) {
  const [laenge, setLaenge] = useState(messtext(h.laengeMm))
  const [radius, setRadius] = useState(messtext(h.radiusMm))
  const [rest, setRest] = useState(feldwert(h.rest))
  const [quelle, setQuelle] = useState<Messquelle>(h.zustand === 'InMaschine' ? 'Maschine' : 'Voreinstellgeraet')
  const { laeuft, fehler, setzeFehler, warnung, sende } = useSenden()
  const sichere = (bestaetigt: boolean) => {
    const falsch: Record<string, string> = {}
    const inhalt = { laengeMm: liesMass(laenge, 'laengeMm', falsch), radiusMm: liesMass(radius, 'radiusMm', falsch), rest: lies(rest, 'rest', falsch), messquelle: quelle, bestaetigt }
    if (Object.keys(falsch).length > 0) { setzeFehler(falsch); return }
    void sende({ k: h.kennzeichen, ...inhalt }, (schluessel) => messe(h.kennzeichen, { ...inhalt, schluessel, version: h.version }), onFertig, abgelehnt)
  }
  const soll = (mm: number | null, tol: number | null) => (mm === null ? undefined : `Soll ${messwert(mm)}${tol === null ? '' : ` ± ${messwert(tol)}`}`)
  const sonst = uebrige(fehler, 'laengeMm', 'radiusMm', 'rest')
  return (
    <form className="tw-rm-form" aria-label="Messen" noValidate onSubmit={(e) => { e.preventDefault(); sichere(false) }}>
      {sonst ? <MessageStrip tone="negative" title="Nicht gesichert.">{sonst}</MessageStrip> : null}
      {warnung ? <MessageStrip tone="warning" title="Stimmt der Wert?" actions={<button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => sichere(true)}>Stimmt, so sichern</button>}>{warnung}</MessageStrip> : null}
      <div className="tw-rm-mengen">
        <Zahlfeld mass id="rz-m-laenge" label="Länge in mm" wert={laenge} onWert={setLaenge} hinweis={soll(h.sollLaengeMm, h.laengeToleranzMm)} fehler={fehler.laengeMm} startfokus />
        <Zahlfeld mass id="rz-m-radius" label="Radius in mm" wert={radius} onWert={setRadius} hinweis={soll(h.sollRadiusMm, h.radiusToleranzMm)} fehler={fehler.radiusMm} />
        {h.standgroessenart ? <Zahlfeld id="rz-m-rest" label={`Rest in ${STANDGROESSE[h.standgroessenart].einheit}`} wert={rest} onWert={setRest} hinweis={h.standgroesse === null ? undefined : `Neu: ${groesse(h.standgroesse, h.standgroessenart)}`} fehler={fehler.rest} /> : null}
      </div>
      <fieldset className="tw-rm-toepfe"><legend>Gemessen</legend>
        {(['Voreinstellgeraet', 'Maschine', 'Hand'] as const).map((q) => <label key={q} className="tw-rm-topf"><input type="radio" name="rz-quelle" checked={quelle === q} onChange={() => setQuelle(q)} />{MESSQUELLE[q]}</label>)}
      </fieldset>
      <div className="tw-rm-knoepfe"><button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" disabled={laeuft}>Sichern</button><Zurueck onClick={onZurueck} /></div>
    </form>
  )
}

function Plattenwechsel({ h, fehler, laeuft, onWahl, onZurueck }: { h: Halter; fehler: Readonly<Partial<Record<string, string>>>; laeuft: boolean; onWahl: (teile: ReturnType<typeof teilangabe>[]) => void; onZurueck: () => void }) {
  const [wahl, setWahl] = useState<Readonly<Record<string, string>>>(() => Object.fromEntries(h.platten.map((p) => [p.komponente, quellvorschlag(p.orte, p.menge, true)])))
  const [versucht, setVersucht] = useState(false)
  const sonst = uebrige(fehler, ...h.platten.map((_, i) => `teile[${i}]`))
  return (
    <form className="tw-rm-form" aria-label="Platte gewechselt" noValidate onSubmit={(e) => { e.preventDefault(); setVersucht(true); if (h.platten.every((p) => wahl[p.komponente])) onWahl(h.platten.map((p) => teilangabe(p.komponente, wahl[p.komponente] ?? ''))) }}>
      {sonst ? <MessageStrip tone="negative" title="Nicht gebucht.">{sonst}</MessageStrip> : null}
      <p className="tw-rm-frage">Woher sind die neuen?</p>
      <Teilewahl teile={h.platten} wahl={wahl} onWahl={(k, w) => setWahl((x) => ({ ...x, [k]: w }))} fehler={(k, i) => fehler[`teile[${i}]`] ?? (versucht && !wahl[k] ? 'Bitte wählen, woher sie kommen.' : undefined)} />
      <div className="tw-rm-knoepfe"><button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" data-startfokus disabled={laeuft}>Platte gewechselt</button><Zurueck onClick={onZurueck} /></div>
    </form>
  )
}

function Einzelheiten({ h }: { h: Halter }) {
  return (
    <details className="tw-rm-andere"><summary>Teile und Verlauf</summary>
      {h.teile.length > 0 ? <ul className="tw-list-plain tw-wz-bestand" aria-label="Eingebaute Teile">{h.teile.map((t) => <li key={t.komponente}><span className="tw-wz-ort"><span className="tw-mono">{t.komponente}</span> {[t.bezeichnung, t.kurztext].filter(Boolean).join(' ')}</span><strong className="tw-wz-menge">{t.menge}</strong></li>)}</ul> : null}
      <ul className="tw-list-plain tw-wz-verlauf" aria-label="Verlauf">
        {h.verlauf.map((b) => <li key={b.id} data-storniert={b.zurueckgenommen || undefined}><span><strong>{b.artText}</strong>{b.zurueckgenommen ? <> <StatusBadge tone="neutral">zurückgenommen</StatusBadge></> : null}<span className="tw-caption tw-vo-unten">{[b.komplettwerkzeug, b.ort, b.bezug ? `für ${b.bezug.text}` : null].filter(Boolean).join(' · ')}</span><span className="tw-caption tw-vo-unten">{[zeitpunkt(b.zeit), b.person].filter(Boolean).join(' ')}</span></span></li>)}
      </ul>
    </details>
  )
}
