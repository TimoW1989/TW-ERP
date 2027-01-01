import { useEffect, useEffectEvent, useState, type RefObject } from 'react'
import { fehlertext } from '../../lib/api'
import { leseAblage, merkeAblage } from '../../lib/geraet'
import { liesMass } from '../../lib/messprotokoll'
import { ablagevorschlag, groesse, messwert, montiere, quellvorschlag, teilangabe, type Halter, type Scanziel } from '../../lib/ruesten'
import { STANDGROESSE, getKomplettwerkzeug, lies, sucheKomplettwerkzeug, type Bezug, type Komplettwerkzeug } from '../../lib/werkzeuge'
import { Auswahlliste } from '../Auswahlliste'
import { MessageStrip } from '../MessageStrip'
import { Grossfeld, Teilewahl, Wahlfeld, Zahlfeld, orteintraege, useOrte } from './Ruestfelder'
import { uebrige, useSenden } from './useSenden'

/** Bekommt einen Scan vor der Seite; true = verwendet. */
export type Scanfang = RefObject<((ziel: Scanziel) => boolean) | null>

const TYPSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Werkzeug' }, { kopf: 'Maß' }]
const T_NUMMER = /^T-\d{4,}$/i

/** Werkzeug zusammenbauen: Woher die Teile kommen und wohin es gelegt wird, ist vorbelegt; meist genügen die Maße und ein Tipp. */
export function Zusammenbau({ typ, kennzeichen, bezug, fangRef, onFertig, onZurueck }: { typ: string | null; /** Leerer Halter, der schon ein Kennzeichen hat. */ kennzeichen: string | null; bezug: Bezug | null; fangRef: Scanfang; onFertig: (h: Halter) => void; onZurueck: () => void }) {
  const [nummer, setNummer] = useState(typ ?? '')
  const [t, setT] = useState<Komplettwerkzeug | null>(null)
  const [wahl, setWahl] = useState<Readonly<Record<string, string>>>({})
  const [halter, setHalter] = useState(kennzeichen ?? '')
  const [laenge, setLaenge] = useState('')
  const [radius, setRadius] = useState('')
  const [rest, setRest] = useState('')
  const [ablage, setAblage] = useState('')
  const [ladefehler, setLadefehler] = useState<string | null>(null)
  const { orte, fehler: ortefehler } = useOrte()
  const { laeuft, fehler, setzeFehler, warnung, sende } = useSenden()
  const gesucht = T_NUMMER.test(nummer.trim()) ? nummer.trim().toUpperCase() : null
  const liegtIn = ablage || ablagevorschlag(orte ?? [], leseAblage())
  const da = t !== null && t.nummer === gesucht ? t : null

  useEffect(() => {
    if (!gesucht) return
    const ctrl = new AbortController()
    getKomplettwerkzeug(gesucht, ctrl.signal).then((x) => {
      setT(x)
      setLadefehler(null)
      setWahl(Object.fromEntries(x.stueckliste.map((z) => [z.komponente, quellvorschlag(z.orte, z.menge, z.schneidet)])))
    }, (e: unknown) => { if (!ctrl.signal.aborted) setLadefehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [gesucht])
  const nimm = useEffectEvent((z: Scanziel) => {
    if (z.art !== 'halter' || kennzeichen !== null) return false
    setHalter(z.kennzeichen)
    return true
  })
  useEffect(() => { fangRef.current = (z) => nimm(z); return () => { fangRef.current = null } }, [fangRef])

  // Steht das Werkzeug schon fest, fehlen nur die Maße; sonst beginnt es mit der Frage, welches.
  const bereit = typ === null || da !== null
  useEffect(() => { if (bereit) document.getElementById(typ === null ? 'rz-typ' : 'rz-laenge')?.focus() }, [bereit, typ])

  const baue = (bestaetigt: boolean) => {
    const falsch: Record<string, string> = {}
    const [laengeMm, radiusMm, reststand] = [liesMass(laenge, 'laengeMm', falsch), liesMass(radius, 'radiusMm', falsch), lies(rest, 'rest', falsch)]
    if (!da) falsch.komplettwerkzeug = 'Bitte das Werkzeug wählen.'
    for (const z of da?.stueckliste ?? []) if (!wahl[z.komponente]) falsch[`teil.${z.komponente}`] = 'Bitte wählen, woher es kommt.'
    if (!liegtIn) falsch.lagerortId = 'Bitte wählen, wohin es gelegt wird.'
    if (Object.keys(falsch).length > 0 || !da) { setzeFehler(falsch); return }
    const inhalt = {
      kennzeichen: halter.trim() || null, komplettwerkzeug: da.nummer, teile: da.stueckliste.map((z) => teilangabe(z.komponente, wahl[z.komponente] ?? '')), lagerortId: liegtIn, laengeMm, radiusMm,
      messquelle: laengeMm === null && radiusMm === null ? null : ('Voreinstellgeraet' as const), rest: reststand, bestaetigt, bezug,
    }
    void sende(inhalt, (schluessel) => montiere({ ...inhalt, schluessel }), (h) => { merkeAblage(liegtIn); onFertig(h) })
  }
  const soll = (mm: number | null, tol: number | null) => (mm === null ? undefined : `Soll ${messwert(mm)}${tol === null ? '' : ` ± ${messwert(tol)}`}`)
  const gesperrt = da?.gesperrt === true
  const sonst = uebrige(fehler, 'komplettwerkzeug', 'kennzeichen', 'laengeMm', 'radiusMm', 'rest', 'lagerortId', ...(da?.stueckliste.flatMap((z, i) => [`teil.${z.komponente}`, `teile[${i}]`]) ?? []))
  return (
    <form className="tw-rm-form" aria-label="Zusammenbauen" noValidate onSubmit={(e) => { e.preventDefault(); baue(false) }}>
      <h3 className="tw-rz-schritt">{kennzeichen ? `${kennzeichen} neu bestücken` : 'Werkzeug zusammenbauen'}</h3>
      {sonst || ortefehler ? <MessageStrip tone="negative" title={sonst ? 'Nicht gebucht.' : undefined}>{sonst || ortefehler}</MessageStrip> : null}
      {warnung ? <MessageStrip tone="warning" title="Stimmt der Wert?" actions={<button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => baue(true)}>Stimmt, so buchen</button>}>{warnung}</MessageStrip> : null}
      {typ === null ? (
        <Grossfeld id="rz-typ" label="Welches Werkzeug?" fehler={fehler.komplettwerkzeug} hinweis={da ? da.bezeichnung : 'T-Nummer oder Bezeichnung eintippen'} breit>
          <div className="tw-control tw-control-select tw-rz-wahl"><Auswahlliste id="rz-typ" freitext lade={sucheKomplettwerkzeug} spalten={TYPSPALTEN} keineTreffer="Kein Komplettwerkzeug gefunden." maxLength={40} value={nummer} onChange={(e) => { setNummer(e.target.value); setzeFehler({}) }} aria-describedby="rz-typ-msg" /></div>
        </Grossfeld>
      ) : da ? <p><span className="tw-mono">{da.nummer}</span> {da.bezeichnung}</p> : null}
      {ladefehler && gesucht && !da ? <MessageStrip tone="negative" title="Werkzeug nicht geladen.">{ladefehler}</MessageStrip> : null}
      {gesperrt ? <MessageStrip tone="warning" title={`${da.nummer} wird nicht mehr verwendet.`}>Bitte die Arbeitsvorbereitung fragen, was stattdessen gilt.</MessageStrip> : null}
      {da && !gesperrt ? (
        <>
          <Teilewahl teile={da.stueckliste} wahl={wahl} onWahl={(k, w) => { setWahl((x) => ({ ...x, [k]: w })); setzeFehler({}) }} fehler={(k, i) => fehler[`teil.${k}`] ?? fehler[`teile[${i}]`]} />
          <div className="tw-rm-mengen">
            <Zahlfeld mass id="rz-laenge" label="Länge in mm" wert={laenge} onWert={setLaenge} hinweis={soll(da.laengeMm, da.laengeToleranzMm)} fehler={fehler.laengeMm} />
            <Zahlfeld mass id="rz-radius" label="Radius in mm" wert={radius} onWert={setRadius} hinweis={soll(da.durchmesserMm === null ? null : da.durchmesserMm / 2, da.durchmesserToleranzMm === null ? null : da.durchmesserToleranzMm / 2)} fehler={fehler.radiusMm} />
            {da.standgroessenart ? <Zahlfeld id="rz-rest" label={`Rest in ${STANDGROESSE[da.standgroessenart].einheit}`} wert={rest} onWert={setRest} hinweis={`Leer: neu, ${groesse(da.standgroesse ?? da.standgroesseKlasse, da.standgroessenart)}`} fehler={fehler.rest} /> : null}
          </div>
          <div className="tw-rm-mengen">
            {kennzeichen === null ? (
              <Grossfeld id="rz-halter" label="Kennzeichen am Halter" hinweis="Scannen. Leer: TW-ERP vergibt das nächste." fehler={fehler.kennzeichen}>
                <input id="rz-halter" className="tw-rm-eingabe" autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={20} aria-invalid={fehler.kennzeichen ? true : undefined} aria-describedby="rz-halter-msg" value={halter} onChange={(e) => setHalter(e.target.value.toUpperCase())} />
              </Grossfeld>
            ) : null}
            <Wahlfeld id="rz-ablage" label="Wohin legen?" filter wert={liegtIn} onWert={setAblage} eintraege={orteintraege(orte)} fehler={fehler.lagerortId} />
          </div>
        </>
      ) : null}
      <div className="tw-rm-knoepfe">
        <button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" disabled={laeuft || !da || gesperrt}>Zusammengebaut</button>
        <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>Zurück</button>
      </div>
    </form>
  )
}
