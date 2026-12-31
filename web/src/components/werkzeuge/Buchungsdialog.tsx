import { useEffect, useRef, useState } from 'react'
import { ApiError, fehlertext, ungewiss } from '../../lib/api'
import { neuerSchluessel } from '../../lib/fertigung'
import { parseNumber } from '../../lib/format'
import { ZUSTAND, buche, getLagerorte, stueck, type Bestandszeile, type Bezug, type Buchung, type Buchungsart, type Feldfehler, type Komponente, type Lagerort, type Zustand } from '../../lib/werkzeuge'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

interface Vorgabe { titel: string; text?: string; knopf: string; /** Zustände, aus denen gebucht werden kann; null = ohne Herkunft. */ von: readonly Zustand[] | null; nach: readonly Zustand[] | null; feld?: string }
const LAGER: readonly Zustand[] = ['Neu', 'Gebraucht', 'ZumSchleifen']
const ARTEN: Readonly<Record<Buchungsart, Vorgabe>> = {
  Entnahme: { titel: 'entnehmen', knopf: 'Entnehmen', von: [...LAGER, 'Schrott'], nach: null },
  Rueckgabe: { titel: 'zurückgeben', knopf: 'Zurückgeben', von: null, nach: ['Gebraucht', 'Neu', 'ZumSchleifen', 'Schrott'] },
  Zugang: { titel: 'einlagern', text: 'Neu gekommen, zum Beispiel aus einer Lieferung.', knopf: 'Einlagern', von: null, nach: ['Neu', 'Gebraucht'] },
  Umlagerung: { titel: 'umlagern', knopf: 'Umlagern', von: [...LAGER, 'Schrott'], nach: ['Neu', 'Gebraucht', 'ZumSchleifen', 'Schrott'] },
  Bruch: { titel: 'gebrochen', knopf: 'Bruch melden', von: LAGER, nach: null },
  Verschleiss: { titel: 'verschlissen', knopf: 'Verschleiß melden', von: LAGER, nach: null },
  Schliff: { titel: 'schleifen', text: 'Vom Fach zum Schleifer geben oder von dort zurücknehmen.', knopf: 'Buchen', von: ['ZumSchleifen', 'Gebraucht', 'BeimSchleifer'], nach: null },
  Korrektur: { titel: 'zählen', text: 'Der Bestand am Platz wird auf die gezählte Menge gesetzt.', knopf: 'Zählung sichern', von: null, nach: ['Neu', 'Gebraucht', 'ZumSchleifen', 'BeimSchleifer', 'Schrott'], feld: 'Gezählt' },
}
const ORTSPALTEN = [{ kopf: 'Platz' }]
const schluesselZu = (b: Pick<Bestandszeile, 'lagerortId' | 'zustand'>) => `${b.lagerortId}|${b.zustand}`

/** Eine Buchung: Was nur einen Platz haben kann, ist schon gewählt, die Menge steht auf 1. Enter bucht, zweimal Drücken bucht einmal. */
export function Buchungsdialog({ k, art, letzterPlatz, bezug = null, onGebucht, onStand, onAbbruch }: {
  k: Komponente
  art: Buchungsart
  /** Dort lag es zuletzt; Vorschlag für Rückgabe und Zugang, wenn gerade nichts da ist. */
  letzterPlatz: string | null
  /** Auftrag, für den gebucht wird. */
  bezug?: Bezug | null
  onGebucht: (k: Komponente, menge: number) => void
  /** Abgelehnt: Vielleicht hat jemand anderes gebucht, die Seite soll nachlesen. */
  onStand: () => void
  onAbbruch: () => void
}) {
  const v = ARTEN[art]
  const quellen = v.von ? k.bestand.filter((b) => v.von?.includes(b.zustand)) : []
  const meldung = art === 'Bruch' || art === 'Verschleiss'
  const plaetze = [...new Map(k.bestand.map((b) => [b.lagerortId, b.lagerort])).keys()]
  const [quelle, setQuelle] = useState(meldung ? '' : quellen.length === 1 && quellen[0] ? schluesselZu(quellen[0]) : '')
  const [ort, setOrt] = useState(plaetze.length === 1 ? plaetze[0] ?? '' : '')
  const [zustand, setZustand] = useState<string>(v.nach?.[0] ?? '')
  const [menge, setMenge] = useState(art === 'Korrektur' ? '' : art === 'Zugang' && k.bestellt > 0 ? String(k.bestellt) : '1')
  const [bemerkung, setBemerkung] = useState('')
  const [orte, setOrte] = useState<readonly Lagerort[] | null>(null)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [laeuft, setLaeuft] = useState(false)
  /** Schlüssel der Eingabe, die unterwegs ist oder war: Dieselbe noch einmal gesendet zählt beim Server nicht doppelt. */
  const gesendet = useRef<{ inhalt: string; schluessel: string } | null>(null)

  const von = quellen.find((b) => schluesselZu(b) === quelle)
  const zurueck = art === 'Schliff' && von?.zustand === 'BeimSchleifer'
  const wohin: readonly Zustand[] | null = zurueck ? ['Gebraucht', 'Schrott'] : art === 'Umlagerung' && von && von.zustand !== 'Neu' ? (v.nach ?? []).filter((z) => z !== 'Neu') : v.nach
  const ziel = wohin?.find((z) => z === zustand) ?? (art === 'Umlagerung' ? wohin?.find((z) => z === von?.zustand) : undefined) ?? wohin?.[0]
  useEffect(() => {
    const ctrl = new AbortController()
    getLagerorte(ctrl.signal).then((l) => {
      setOrte(l)
      const zuletzt = letzterPlatz ? l.find((x) => x.pfad === letzterPlatz && !x.gesperrt) : undefined
      if (zuletzt) setOrt((o) => o || zuletzt.id)
    }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler({ alles: `Lagerorte nicht geladen. ${fehlertext(e)}` }) })
    return () => ctrl.abort()
  }, [letzterPlatz])

  const waehleQuelle = (b: Bestandszeile | null) => {
    setQuelle(b ? schluesselZu(b) : '')
    setFehler({})
    if (art === 'Umlagerung' && b) { setZustand(b.zustand); setOrt((o) => (o === b.lagerortId ? '' : o)) }
  }
  const sende = async () => {
    if (laeuft) return
    const n = parseNumber(menge)
    const falsch: Record<string, string> = {}
    if (!menge.trim()) falsch.menge = art === 'Korrektur' ? 'Wie viele liegen dort?' : 'Bitte die Menge eintragen.'
    else if (!Number.isInteger(n) || n < (art === 'Korrektur' ? 0 : 1)) falsch.menge = 'Bitte eine ganze Zahl.'
    if (v.von && !meldung && !von) falsch.vonLagerort = quellen.length === 0 ? 'Hier liegt nichts, was sich buchen lässt.' : 'Bitte antippen, woher es kommt.'
    if (wohin && !ort) falsch.nachLagerort = 'Bitte den Platz wählen.'
    if (Object.keys(falsch).length > 0) { setFehler(falsch); if (falsch.menge) document.getElementById('wz-b-menge')?.focus(); return }
    const inhalt: Omit<Buchung, 'schluessel'> = { art, menge: n, vonLagerortId: von?.lagerortId ?? null, vonZustand: von?.zustand ?? null, nachLagerortId: wohin ? ort : null, nachZustand: wohin ? ziel ?? null : null, bemerkung: bemerkung.trim() || null, ...(bezug ? { bezug } : {}) }
    const text = JSON.stringify(inhalt)
    if (gesendet.current?.inhalt !== text) gesendet.current = { inhalt: text, schluessel: neuerSchluessel() }
    setLaeuft(true)
    try {
      onGebucht(await buche(k.nummer, { ...inhalt, schluessel: gesendet.current.schluessel }), n)
    } catch (e) {
      setLaeuft(false)
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) setFehler(e.fields)
      else setFehler({ alles: ungewiss(e) ? 'Keine Antwort vom Server. Bitte noch einmal drücken, es wird nur einmal gebucht.' : fehlertext(e) })
      if (!ungewiss(e)) onStand()
    }
  }
  const zeilenfehler = fehler.alles ?? fehler.art ?? fehler.bemerkung ?? fehler.schluessel
  return (
    <Dialog id="wz-buchung" titel={`${k.nummer} ${k.bezeichnung} ${v.titel}`} text={v.text} onAbbruch={onAbbruch} formular>
      {zeilenfehler ? <MessageStrip tone="negative" title="Nicht gebucht.">{zeilenfehler}</MessageStrip> : null}
      <form className="tw-form" aria-label="Buchung" noValidate onSubmit={(e) => { e.preventDefault(); void sende() }}>
        {v.von ? (
          <fieldset className="tw-wz-wahl" aria-describedby={fehler.vonLagerort ?? fehler.vonZustand ? 'wz-b-von-msg' : undefined}>
            <legend className="tw-label">Woher</legend>
            {meldung ? <label className="tw-check tw-wz-platz"><input type="radio" name="wz-b-von" checked={quelle === ''} onChange={() => waehleQuelle(null)} />war schon entnommen</label> : null}
            {quellen.map((b) => (
              <label key={schluesselZu(b)} className="tw-check tw-wz-platz"><input type="radio" name="wz-b-von" checked={quelle === schluesselZu(b)} onChange={() => waehleQuelle(b)} /><span>{b.lagerort} · {ZUSTAND[b.zustand]} · <strong>{stueck(b.menge)}</strong></span></label>
            ))}
            {quellen.length === 0 && !meldung ? <p className="tw-muted">Hier liegt nichts, was sich buchen lässt.</p> : null}
            {fehler.vonLagerort ?? fehler.vonZustand ? <p id="wz-b-von-msg" className="tw-msg tw-msg-error" role="alert">{fehler.vonLagerort ?? fehler.vonZustand}</p> : null}
          </fieldset>
        ) : null}
        <div className="tw-form-grid">
          {wohin ? (
            <>
              <Field id="wz-b-ort" label={art === 'Korrektur' ? 'Platz' : 'Wohin'} required error={fehler.nachLagerort} hint={orte?.length === 0 ? 'Es gibt noch keinen Lagerort. Anlegen unter OWZ1.' : undefined}>
                <Auswahlliste id="wz-b-ort" filter leer={ort ? undefined : 'Bitte wählen'} keineTreffer="Kein Platz gefunden." aria-required="true" value={ort} spalten={ORTSPALTEN} onChange={(e) => { setOrt(e.target.value); setFehler({}) }}
                  eintraege={(orte ?? []).filter((l) => !l.gesperrt || art === 'Korrektur').map((l) => ({ wert: l.id, text: l.pfad, zellen: [l.pfad] }))} {...fieldAria('wz-b-ort', fehler.nachLagerort, orte?.length === 0 ? 'hint' : undefined)} />
              </Field>
              <Field id="wz-b-zustand" label="Zustand" error={fehler.nachZustand}>
                <Auswahlliste id="wz-b-zustand" value={ziel ?? ''} onChange={(e) => { setZustand(e.target.value); setFehler({}) }} eintraege={wohin.map((z) => ({ wert: z, text: ZUSTAND[z] }))} {...fieldAria('wz-b-zustand', fehler.nachZustand)} />
              </Field>
            </>
          ) : null}
          <Field id="wz-b-menge" label={v.feld ?? 'Menge'} unit="Stück" number required error={fehler.menge}>
            <input id="wz-b-menge" className="tw-input tw-input-end" data-startfokus inputMode="numeric" autoComplete="off" maxLength={7} aria-required="true" value={menge} onFocus={(e) => e.target.select()} onChange={(e) => { setMenge(e.target.value); setFehler({}) }} {...fieldAria('wz-b-menge', fehler.menge)} />
          </Field>
          <Field id="wz-b-bemerkung" label="Bemerkung" wide>
            <input id="wz-b-bemerkung" className="tw-input" autoComplete="off" maxLength={300} value={bemerkung} onChange={(e) => setBemerkung(e.target.value)} />
          </Field>
        </div>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>{v.knopf}</button>
        </div>
      </form>
    </Dialog>
  )
}
