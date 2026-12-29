import { useEffect, useState, type ReactNode } from 'react'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import {
  angebotskennung, bestellbar, folgtTeil, fordereFreigabe, getAbsagegruende, getAnnahmewarnungen, getVereinbarungsvorschlag, legeVereinbarungenAn, massUndMaterial, mitPosition, meldeNachgefasst, nimmAn, pruefeAnnahme, sagAb,
  type Absagegrund, type Angebot, type Annahmevorschau, type Annahmewarnung, type BestehendeVereinbarung, type Bestellzeile, type Feldfehler, type Vereinbarungsvorschlag,
} from '../../lib/angebot'
import { ApiError, fehlertext } from '../../lib/api'
import { formatDate, isoDate } from '../../lib/datum'
import { mitFehlerfokus } from '../../lib/fokus'
import { feldwert, formatNumber, parseNumber, zahlmeldung } from '../../lib/format'
import { geldText, jeText } from '../../lib/preise'
import { hrefFor } from '../../lib/router'
import { nachAblauf } from './texte'

type Satz = Pick<Angebot, 'id' | 'version' | 'nummer' | 'versionsnummer' | 'gueltigBis'>
interface Ende { onAbbruch: () => void; onFertig: (x: Angebot) => void }

/** Senden mit Feldfehlern und Meldung; ein zweiter Klick zählt nicht. */
function useSenden() {
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const sende = async (tu: () => Promise<void>, beiFehler?: (e: ApiError) => void) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try { await tu() } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      if (e instanceof ApiError) beiFehler?.(e)
      if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFehler(felder))
      else setMeldung(e instanceof ApiError && e.status === 409 && e.aktuelleVersion !== null ? `${fehlertext(e)} Bitte schließen und neu laden.` : fehlertext(e))
    } finally { setLaeuft(false) }
  }
  return { fehler, setFehler, meldung, laeuft, sende }
}

function Rahmen({ id, titel, text, meldung, aktion, laeuft, gesperrt = false, ton = 'emphasized', onAbbruch, onSenden, children }: { id: string; titel: string; text?: string; meldung: string | null; aktion: string; laeuft: boolean; gesperrt?: boolean; ton?: 'emphasized' | 'negative'; onAbbruch: () => void; onSenden: () => void; children: ReactNode }) {
  return (
    <Dialog id={id} formular titel={titel} text={text} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); onSenden() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht übernommen.">{meldung}</MessageStrip> : null}
        {children}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className={`tw-btn tw-btn-${ton}`} disabled={laeuft || gesperrt}>{aktion}</button>
        </div>
      </form>
    </Dialog>
  )
}

/** Freigabe anfordern; ein Satz dazu ist möglich, aber nicht nötig. */
export function Freigabedialog({ a, onAbbruch, onFertig }: { a: Angebot } & Ende) {
  const [bitte, setBitte] = useState('')
  const { fehler, meldung, laeuft, sende } = useSenden()
  return (
    <Rahmen id="va-freigabe" titel={`Freigabe für ${angebotskennung(a)} anfordern`} text={`${a.freigabe.gruende.join('; ')}. Wer freigeben darf, bekommt eine Aufgabe; danach kommt eine zurück.`} meldung={meldung} aktion="Anfordern" laeuft={laeuft} onAbbruch={onAbbruch}
      onSenden={() => void sende(async () => onFertig(await fordereFreigabe(a, bitte)))}>
      <Field id="va-bitte" label="Was die Person wissen soll (optional)" error={fehler.grund} wide>
        <input id="va-bitte" className="tw-input" maxLength={200} autoComplete="off" data-startfokus value={bitte} onChange={(e) => setBitte(e.target.value)} {...fieldAria('va-bitte', fehler.grund)} />
      </Field>
    </Rahmen>
  )
}

export function Nachfassdialog({ a, onAbbruch, onFertig }: { a: Satz } & Ende) {
  const [text, setText] = useState('')
  const [wieder, setWieder] = useState('')
  const { fehler, meldung, laeuft, sende } = useSenden()
  return (
    <Rahmen id="va-nachfassen" titel={`Zu Angebot ${angebotskennung(a)} nachgefasst`} meldung={meldung} aktion="Festhalten" laeuft={laeuft} onAbbruch={onAbbruch} onSenden={() => void sende(async () => onFertig(await meldeNachgefasst(a, text, wieder || null)))}>
      <Field id="va-notiz" label="Was ist besprochen?" required error={fehler.text} wide>
        <textarea id="va-notiz" className="tw-input" rows={3} maxLength={1000} data-startfokus aria-required="true" value={text} onChange={(e) => setText(e.target.value)} {...fieldAria('va-notiz', fehler.text)} />
      </Field>
      <Field id="va-wieder" label="Wieder nachfassen am" error={fehler.wieder} hint="Leer: erst wieder kurz vor dem Ablauf">
        <input id="va-wieder" className="tw-input" type="date" value={wieder} onChange={(e) => setWieder(e.target.value)} {...fieldAria('va-wieder', fehler.wieder, 'h')} />
      </Field>
      {wieder > a.gueltigBis ? <MessageStrip tone="warning" title="Zu spät?">{`Der Termin liegt ${nachAblauf(a)}.`}</MessageStrip> : null}
    </Rahmen>
  )
}

/** Neben einem Häkchen, ohne das es nicht weitergeht. */
function Pflichthaken({ id, text, an, falsch, onAendern }: { id: string; text: string; an: boolean; falsch: boolean; onAendern: (an: boolean) => void }) {
  return (
    <div>
      <label className="tw-check"><input id={id} type="checkbox" checked={an} {...fieldAria(id, falsch ? HAKEN_FEHLT : undefined)} onChange={(e) => onAendern(e.target.checked)} />{text}</label>
      {falsch ? <p id={`${id}-msg`} className="tw-msg tw-msg-error" role="alert">{HAKEN_FEHLT}</p> : null}
    </div>
  )
}

/** Grund aus der Liste, dazu Freitext. */
function Grundfelder({ id, label, grund, text, fehler, feld, textfeld, onGrund, onText }: { id: string; label: string; grund: string; text: string; fehler: Feldfehler; feld: string; textfeld: string; onGrund: (g: string) => void; onText: (t: string) => void }) {
  const [gruende, setGruende] = useState<Absagegrund[]>([])
  useEffect(() => {
    const ctrl = new AbortController()
    getAbsagegruende(ctrl.signal).then(setGruende, () => undefined)
    return () => ctrl.abort()
  }, [])
  const pflicht = gruende.find((g) => g.schluessel === grund)?.textPflicht
  return (
    <>
      <Field id={`${id}-grund`} label={label} required error={fehler[feld]}>
        <Auswahlliste id={`${id}-grund`} leer="Bitte wählen" value={grund} eintraege={gruende.map((g) => ({ wert: g.schluessel, text: g.text }))} onChange={(e) => onGrund(e.target.value)} {...fieldAria(`${id}-grund`, fehler[feld])} />
      </Field>
      <Field id={`${id}-text`} label={pflicht ? 'Was genau?' : 'Einzelheiten (optional)'} required={pflicht} error={fehler[textfeld]} wide>
        <input id={`${id}-text`} className="tw-input" maxLength={200} autoComplete="off" value={text} onChange={(e) => onText(e.target.value)} {...fieldAria(`${id}-text`, fehler[textfeld])} />
      </Field>
    </>
  )
}

/** „20 Zuschnitt aus Platte, 200 × 50 × 20 mm, PE1000“. */
const positionstext = (p: Angebot['positionen'][number]) => [`${p.nummer} ${p.bezeichnung}`, massUndMaterial(p)].filter(Boolean).join(', ')

/** Absage des ganzen Angebots oder nur einzelner Positionen. */
export function Absagedialog({ a, onAbbruch, onFertig }: { a: Angebot } & Ende) {
  const rest = a.status === 'TeilweiseAngenommen'
  const wahl = rest ? bestellbar(a).filter((p) => !p.antwort) : a.positionen.filter((p) => p.art !== 'Text' && !p.antwort && !folgtTeil(a, p))
  const [positionen, setPositionen] = useState<number[]>(() => wahl.map((p) => p.nummer))
  const [grund, setGrund] = useState('')
  const [text, setText] = useState('')
  const { fehler, meldung, laeuft, sende } = useSenden()
  const alle = positionen.length === wahl.length
  return (
    <Rahmen id="va-absage" titel={rest ? `Rest von Angebot ${angebotskennung(a)} absagen` : `Absage zu Angebot ${angebotskennung(a)}`} text={rest ? 'Was bestellt ist, bleibt bestellt.' : undefined} meldung={meldung} aktion={alle ? (rest ? 'Rest absagen' : 'Ganz abgesagt') : 'Positionen absagen'} ton="negative" laeuft={laeuft} onAbbruch={onAbbruch} onSenden={() => void sende(async () => onFertig(await sagAb(a, grund, text, alle ? null : positionen)))}>
      <div data-startfokus tabIndex={-1} className="tw-form">
        <Grundfelder id="va-absage" label={rest ? 'Warum bestellt der Kunde den Rest nicht?' : 'Warum bestellt der Kunde nicht?'} grund={grund} text={text} fehler={fehler} feld="grund" textfeld="text" onGrund={setGrund} onText={setText} />
      </div>
      {wahl.length > 1 ? (
        <fieldset className="tw-va-wahl">
          <legend className="tw-label">Abgesagte Positionen</legend>
          {wahl.map((p) => <label key={p.id} className="tw-check"><input type="checkbox" checked={positionen.includes(p.nummer)} onChange={(e) => { const angehakt = e.target.checked; setPositionen((x) => (angehakt ? [...x, p.nummer] : x.filter((n) => n !== p.nummer))) }} />{positionstext(p)}</label>)}
          {fehler.positionen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.positionen}</p> : null}
        </fieldset>
      ) : null}
    </Rahmen>
  )
}

/** So lange nach der letzten Eingabe wird gerechnet. */
const PAUSE_MS = 300
const SPERRE = 'sperre'
const HAKEN_FEHLT = 'Bitte hier bestätigen.'
/** Halb getippte Jahreszahlen sind kein Bestelldatum. */
const DATUM = /^[2-9]\d{3}-\d\d-\d\d$/
/** „Position 10: …“; Hinweise zur ganzen Bestellung ohne Vorsatz. */
const warntext = (w: Annahmewarnung) => (w.position === null ? w.text : mitPosition(w.position, w.text))

/** „6 Stk zu 79,05 € = 474,30 €“. */
const zeilentext = (z: Bestellzeile, waehrung: string) =>
  `${feldwert(z.menge)} ${z.einheitText} zu ${geldText(z.preis, waehrung)}${z.preiseinheit === 1 ? '' : ` je ${jeText(z.preiseinheit, z.einheitText)}`} = ${geldText(z.wert, waehrung)}`

/** Bestellung des Kunden: was, wie viel, mit welcher Nummer. Warnungen stehen gleich da und verlangen einen Grund. */
export function Annahmedialog({ a, onAbbruch, onFertig }: { a: Angebot } & Ende) {
  const wahl = bestellbar(a)
  const [mengen, setMengen] = useState<Readonly<Record<number, string>>>(() => Object.fromEntries(wahl.filter((p) => p.zaehlweise === 'Normal' && !p.antwort).map((p) => [p.nummer, p.mengen.length === 1 ? feldwert(p.mengen[0]?.menge ?? null) : ''])))
  const [f, setF] = useState({ bestellnummer: '', bestelldatum: isoDate(new Date()), telefonisch: false, besteller: a.ansprechpartner ?? '', restAbgesagt: false, restgrund: '', resttext: '', entscheidung: '' })
  const [warnungen, setWarnungen] = useState<Annahmewarnung[]>([])
  const [hinweise, setHinweise] = useState<string[]>([])
  /** Warum es gar nicht geht: eine andere Version ist schon bestellt. */
  const [sperre, setSperre] = useState<string | null>(null)
  const { fehler, setFehler, meldung, laeuft, sende } = useSenden()
  // Ob das Angebot abgelaufen ist und welcher Preis galt, hängt am Tag der Bestellung, nicht am Tag der Erfassung.
  useEffect(() => {
    if (!DATUM.test(f.bestelldatum)) return
    const ctrl = new AbortController()
    getAnnahmewarnungen(a, f.bestelldatum, ctrl.signal).then((x) => {
      setWarnungen((alt) => [...x.warnungen, ...alt.filter((w) => w.schluessel.startsWith('bestellnummer:') && !x.warnungen.some((n) => n.schluessel === w.schluessel))])
      setHinweise(x.hinweise ?? [])
      setSperre(x.sperre ?? null)
    }, () => undefined)
    return () => ctrl.abort()
  }, [a, f.bestelldatum])
  const [vorschau, setVorschau] = useState<{ frage: string; v: Annahmevorschau } | null>(null)
  /** Bestätigter Preis für eine andere Menge als angeboten; ein anderer Preis gilt nicht als bestätigt. */
  const [bestaetigt, setBestaetigt] = useState('')
  const eingabe = Object.entries(mengen).map(([nummer, text]) => ({ position: Number(nummer), menge: text.trim() ? parseNumber(text) : null }))
  const frage = eingabe.length > 0 && eingabe.every((p) => p.menge === null || p.menge > 0) ? JSON.stringify(eingabe) : ''
  useEffect(() => {
    if (!frage) return
    const ctrl = new AbortController()
    const uhr = window.setTimeout(() => { pruefeAnnahme(a, JSON.parse(frage) as typeof eingabe, ctrl.signal).then((v) => { if (!ctrl.signal.aborted) setVorschau({ frage, v }) }, () => undefined) }, PAUSE_MS)
    return () => { window.clearTimeout(uhr); ctrl.abort() }
  }, [a, frage])
  const v = frage && vorschau?.frage === frage ? vorschau.v : null
  const teile = v?.warnungen ?? []
  const teilschluessel = teile.map((w) => w.schluessel).join(' ')
  const [geprueft, setGeprueft] = useState('')
  const setze = (teil: Partial<typeof f>) => setF((x) => ({ ...x, ...teil }))
  const waehle = (nummer: number, an: boolean) => setMengen((m) => {
    const p = wahl.find((x) => x.nummer === nummer)
    if (!an || !p) return Object.fromEntries(Object.entries(m).filter(([k]) => Number(k) !== nummer))
    // Von einer Gruppe aus Hauptposition und Alternativen geht nur eine.
    const gruppe = p.zaehlweise === 'Alternative' ? p.bezug : p.id
    const andere = p.zaehlweise === 'Optional' ? [] : wahl.filter((x) => x.nummer !== nummer && x.zaehlweise !== 'Optional' && (x.zaehlweise === 'Alternative' ? x.bezug : x.id) === gruppe).map((x) => x.nummer)
    return { ...Object.fromEntries(Object.entries(m).filter(([k]) => !andere.includes(Number(k)))), [nummer]: p.mengen.length === 1 ? feldwert(p.mengen[0]?.menge ?? null) : '' }
  })
  const zeigt = warnungen.filter((w) => w.position === null || w.position in mengen)
  const gesperrt = zeigt.find((w) => w.schluessel === SPERRE)
  const geaendert = zeigt.filter((w) => w.schluessel !== SPERRE && !w.nurBestaetigen)
  const pruefen = zeigt.filter((w) => w.nurBestaetigen)
  const pruefschluessel = pruefen.map((w) => w.schluessel).join(' ')
  const begruenden = zeigt.length > pruefen.length
  /** Der Server nennt nur „entscheidung“; die Meldung gehört dorthin, wo etwas fehlt. */
  const [ohneHaken, ohneTeilhaken] = [Boolean(fehler.entscheidung) && pruefen.length > 0 && geprueft !== pruefschluessel, Boolean(fehler.entscheidung) && teile.length > 0 && bestaetigt !== teilschluessel]
  const ohneGrund = (ohneHaken || ohneTeilhaken) && f.entscheidung.trim() ? undefined : fehler.entscheidung
  const gewaehlt = (p: Angebot['positionen'][number]) => p.nummer in mengen || wahl.some((x) => x.zaehlweise === 'Alternative' && x.bezug === p.id && x.nummer in mengen)
  const rest = wahl.some((p) => p.zaehlweise === 'Normal' && p.antwort?.antwort !== 'Abgesagt' && !gewaehlt(p))
  const gilt = a.gueltigBis >= isoDate(new Date())
  const restOffen = rest && gilt && !f.restAbgesagt
  const senden = () => {
    const falsch: Record<string, string> = {}
    const positionen = Object.entries(mengen).map(([nummer, text]) => {
      const menge = text.trim() ? parseNumber(text) : null
      if (menge !== null && Number.isNaN(menge)) falsch[`position.${nummer}`] = zahlmeldung(text, `„${text.trim()}“ ist keine Zahl.`)
      return { position: Number(nummer), menge }
    })
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    void sende(async () => onFertig(await nimmAn(a, {
      bestellnummer: f.bestellnummer.trim() || null, bestelldatum: f.bestelldatum || null, telefonisch: f.telefonisch, besteller: f.telefonisch ? f.besteller.trim() || null : null, positionen,
      restOffen, restgrund: rest && !restOffen ? f.restgrund || null : null, resttext: rest && !restOffen ? f.resttext.trim() || null : null, entscheidung: f.entscheidung.trim() || null, geseheneWarnungen: [...zeigt.filter((w) => !w.nurBestaetigen || geprueft === pruefschluessel), ...(teilschluessel && bestaetigt === teilschluessel ? teile : [])].map((w) => w.schluessel),
    // Der Server kennt mehr als beim Öffnen: dieselbe Bestellnummer in einem anderen Angebot, inzwischen geänderte Preise. Andere Mengen zeigt die Vorschau.
    })), (e) => { if (e.fields.entscheidung) setWarnungen((e.warnungen as Annahmewarnung[]).filter((w) => !w.schluessel.startsWith('teilmenge:'))) })
  }
  return (
    <Rahmen id="va-annahme" titel={`Bestellung zu Angebot ${angebotskennung(a)}`} meldung={meldung} aktion="Bestellt" laeuft={laeuft} gesperrt={sperre !== null} onAbbruch={onAbbruch} onSenden={senden}>
      {sperre ? <MessageStrip tone="negative" title="Hier lässt sich nichts mehr bestellen.">{sperre}</MessageStrip> : null}
      {gesperrt ? <MessageStrip tone="warning" title="Der Kunde ist gesperrt.">{`${gesperrt.text} Die Bestellung lässt sich mit Grund festhalten; einen Auftrag gibt es erst, wenn die Sperre aufgehoben ist.`}</MessageStrip> : null}
      {geaendert.length > 0 ? <MessageStrip tone="warning" title="Seit dem Angebot hat sich etwas geändert.">{geaendert.map(warntext).join(' ')}</MessageStrip> : null}
      {pruefen.length > 0 ? (
        <>
          <MessageStrip tone="warning" title="Bitte prüfen.">{pruefen.map(warntext).join(' ')}</MessageStrip>
          <Pflichthaken id="va-geprueft" text="Geprüft, trotzdem bestellen" an={geprueft === pruefschluessel} falsch={ohneHaken} onAendern={(an) => { setGeprueft(an ? pruefschluessel : ''); setFehler({}) }} />
        </>
      ) : null}
      <div className="tw-form-grid tw-va-texte">
        <Field id="va-bestellnummer" label="Bestellnummer des Kunden" required={!f.telefonisch} error={fehler.bestellnummer}>
          <input id="va-bestellnummer" className="tw-input" maxLength={100} autoComplete="off" data-startfokus aria-required={!f.telefonisch} value={f.bestellnummer} onChange={(e) => { setze({ bestellnummer: e.target.value }); setWarnungen((x) => x.filter((w) => !w.schluessel.startsWith('bestellnummer:'))) }} {...fieldAria('va-bestellnummer', fehler.bestellnummer)} />
        </Field>
        <Field id="va-bestelldatum" label="Bestellt am" required error={fehler.bestelldatum}>
          <input id="va-bestelldatum" className="tw-input" type="date" aria-required="true" value={f.bestelldatum} onChange={(e) => setze({ bestelldatum: e.target.value })} {...fieldAria('va-bestelldatum', fehler.bestelldatum)} />
        </Field>
      </div>
      {hinweise.length > 0 ? <MessageStrip tone="information" title="Zur Kenntnis.">{hinweise.join(' ')}</MessageStrip> : null}
      <label className="tw-check"><input type="checkbox" checked={f.telefonisch} onChange={(e) => setze({ telefonisch: e.target.checked })} />Am Telefon bestellt</label>
      {f.telefonisch ? (
        <Field id="va-besteller" label="Bestellt von" required error={fehler.besteller}>
          <input id="va-besteller" className="tw-input" maxLength={100} autoComplete="off" aria-required="true" value={f.besteller} onChange={(e) => setze({ besteller: e.target.value })} {...fieldAria('va-besteller', fehler.besteller)} />
        </Field>
      ) : null}
      <fieldset className="tw-va-wahl">
        <legend className="tw-label">Bestellte Positionen</legend>
        {wahl.map((p) => {
          const id = `va-menge-${p.nummer}`
          const an = p.nummer in mengen
          const einzige = p.mengen.length === 1 ? p.mengen[0] : undefined
          const text = mengen[p.nummer]?.trim() ?? ''
          const f1 = fehler[`position.${p.nummer}`] ?? (text ? v?.fehler?.[p.nummer] : undefined)
          // Bis der Server gerechnet hat, gilt der angebotene Preis zur angebotenen Menge.
          const wie = p.mengen.find((m) => feldwert(m.menge) === text) ?? (an ? undefined : einzige)
          const zeile = v?.positionen.find((z) => z.position === p.nummer) ?? (wie?.preis != null && wie.wert != null ? { ...wie, position: p.nummer, preis: wie.preis, wert: wie.wert, hinweis: null } : null)
          const masse = massUndMaterial(p)
          const setzeMenge = (wert: string) => { setMengen((m) => ({ ...m, [p.nummer]: wert })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => k !== `position.${p.nummer}`))) }
          return (
            <div key={p.id} className="tw-va-bestellzeile">
              <div>
                <label className="tw-check"><input type="checkbox" checked={an} onChange={(e) => waehle(p.nummer, e.target.checked)} /><span>{`${p.nummer} ${p.bezeichnung}`}{p.zaehlweise === 'Normal' ? '' : p.zaehlweise === 'Alternative' ? ' (Alternative)' : ' (auf Wunsch)'}</span></label>
                {masse ? <p className="tw-caption">{masse}</p> : null}
                {zeile ? <p className="tw-caption">{zeilentext(zeile, a.waehrung)}</p> : null}
                {zeile?.hinweis ? <p className="tw-caption">{zeile.hinweis}</p> : null}
                {an && zeile && 'vorschlag' in zeile && zeile.vorschlag ? <p className="tw-va-hinweis" role="status">{`${zeile.vorschlag.text}. Nur intern; die bestellte Menge bleibt, bis der Kunde sie ändert.`}</p> : null}
              </div>
              {an ? (
                <Field id={id} label={`Menge, Position ${p.nummer}`} number unit={p.mengen[0]?.einheitText} error={f1}
                  extra={p.mengen.length > 1 ? <span className="tw-va-stufen">{p.mengen.map((m) => <button key={m.id} type="button" className="tw-link" onClick={() => setzeMenge(feldwert(m.menge))}>{`${feldwert(m.menge)} zu ${m.preis === null ? '–' : formatNumber(m.preis)}${m.preiseinheit === 1 ? '' : ` je ${jeText(m.preiseinheit, m.einheitText)}`}`}</button>)}</span> : null}>
                  <input id={id} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" readOnly={p.art === 'Einmalkosten'} value={mengen[p.nummer] ?? ''} onChange={(e) => setzeMenge(e.target.value)} {...fieldAria(id, f1)} />
                </Field>
              ) : null}
            </div>
          )
        })}
        {v?.positionen.filter((z) => !wahl.some((p) => p.nummer === z.position)).map((z) => {
          const p = a.positionen.find((x) => x.nummer === z.position)
          const teil = a.positionen.find((x) => x.id === p?.bezug)?.nummer
          return (
            <div key={z.position} className="tw-va-bestellzeile">
              <div>
                <p>{`${z.position} ${p?.bezeichnung ?? ''}`}</p>
                <p className="tw-caption">{`Einmalkosten${teil ? ` zu Position ${teil}` : ''}: ${zeilentext(z, a.waehrung)}`}</p>
              </div>
            </div>
          )
        })}
        {fehler.positionen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.positionen}</p> : null}
        {v && v.positionen.length > 0 ? <p role="status"><strong>{`Bestellwert ${geldText(v.wert, a.waehrung)}`}</strong>{v.zuschlaege.map((z) => ` + ${z.text}${z.betrag === null ? '' : ` ${geldText(z.betrag, a.waehrung)}`}`).join('')}</p> : null}
      </fieldset>
      {v?.mindermenge ? <MessageStrip tone="information" title="Unter dem Mindestauftragswert.">{v.mindermenge}</MessageStrip> : null}
      {teile.length > 0 ? (
        <>
          <MessageStrip tone="warning" title="Andere Menge als angeboten">{teile.map(warntext).join(' ')}</MessageStrip>
          <Pflichthaken id="va-teilpreis" text="Der Kunde bestellt zu diesem Preis" an={bestaetigt === teilschluessel} falsch={ohneTeilhaken} onAendern={(an) => { setBestaetigt(an ? teilschluessel : ''); setFehler({}) }} />
        </>
      ) : null}
      {fehler.entscheidung && !begruenden && !ohneHaken && !ohneTeilhaken ? <p className="tw-msg tw-msg-error" role="alert">{fehler.entscheidung}</p> : null}
      {rest ? (
        <fieldset className="tw-va-wahl">
          <legend className="tw-label">Was ist mit dem Rest?</legend>
          <label className="tw-check"><input type="radio" name="va-rest" checked={restOffen} disabled={!gilt} onChange={() => setze({ restAbgesagt: false })} />Rest noch offen</label>
          <p className="tw-caption">{gilt ? `Bleibt im Nachfassen und lässt sich bis ${formatDate(a.gueltigBis)} zu den Bedingungen des Angebots bestellen.` : `Das Angebot galt nur bis ${formatDate(a.gueltigBis)}; der Rest braucht ein neues.`}</p>
          <label className="tw-check"><input type="radio" name="va-rest" checked={!restOffen} onChange={() => setze({ restAbgesagt: true })} />Rest abgesagt</label>
        </fieldset>
      ) : null}
      {rest && !restOffen ? <Grundfelder id="va-rest" label="Warum bestellt der Kunde den Rest nicht?" grund={f.restgrund} text={f.resttext} fehler={fehler} feld="restgrund" textfeld="resttext" onGrund={(restgrund) => setze({ restgrund })} onText={(resttext) => setze({ resttext })} /> : null}
      {begruenden ? (
        <Field id="va-entscheidung" label={gesperrt ? (geaendert.length > 0 ? 'Warum trotzdem annehmen?' : 'Warum trotz der Sperre annehmen?') : 'Warum trotzdem zu diesen Preisen?'} required error={ohneGrund} wide>
          <input id="va-entscheidung" className="tw-input" maxLength={200} autoComplete="off" aria-required="true" value={f.entscheidung} onChange={(e) => setze({ entscheidung: e.target.value })} {...fieldAria('va-entscheidung', ohneGrund)} />
        </Field>
      ) : null}
    </Rahmen>
  )
}

/** Was der Kunde heute zahlt, neben dem, was er künftig zahlen soll; der Haken an der Position verdrängt es. */
function Bestehend({ b, position, je }: { b: BestehendeVereinbarung; position: number; je: number }) {
  return (
    <div className="tw-va-vergleich">
      <p className="tw-va-hinweis">Schon vereinbart: <a className="tw-link" href={hrefFor({ page: 'vereinbarung', nummer: b.nummer })}>{b.nummer}</a>{` (${b.aus}), ab ${formatDate(b.gueltigAb)}${b.gueltigBis ? ` bis ${formatDate(b.gueltigBis)}` : ''}. Mit Haken gelten an gemeinsamen Tagen die neuen Preise.`}</p>
      {b.stufen.length > 0 ? (
        <table className="tw-table" aria-label={`Preise bisher und neu, Position ${position}`}>
          <thead><tr><th scope="col" className="tw-end">ab Menge</th><th scope="col" className="tw-end">bisher</th><th scope="col" className="tw-end">neu</th></tr></thead>
          <tbody>{b.stufen.map((s) => <tr key={s.abMenge}><td className="tw-end">{feldwert(s.abMenge)}</td><td className="tw-end">{formatNumber(s.bisher)}</td><td className="tw-end">{s.neu > s.bisher ? <strong>{formatNumber(s.neu)}</strong> : formatNumber(s.neu)}</td></tr>)}</tbody>
        </table>
      ) : null}
      {b.stufen.length > 0 && je !== 1 ? <p className="tw-caption">{`Preise je ${feldwert(je)}`}</p> : null}
      {b.teurer ? <MessageStrip tone="warning" title="Für den Kunden wird es teurer.">Die bestehenden Preise sind günstiger. Nur ankreuzen, wenn das mit dem Kunden so besprochen ist.</MessageStrip> : null}
      {b.vergleichbar ? null : <p className="tw-va-hinweis">Andere Einheit oder Währung: Die Preise lassen sich nicht nebeneinander zeigen.</p>}
    </div>
  )
}

/** Bestellte Preise für den Kunden festschreiben (VK19). */
export function Vereinbarungsdialog({ a, onAbbruch, onFertig }: { a: Angebot; onAbbruch: () => void; onFertig: (nummern: string[], wartend: string[]) => void }) {
  const [v, setV] = useState<Vereinbarungsvorschlag | null>(null)
  const [positionen, setPositionen] = useState<number[]>([])
  const [bis, setBis] = useState('')
  const [laden, setLaden] = useState<string | null>(null)
  const { fehler, meldung, laeuft, sende } = useSenden()
  useEffect(() => {
    const ctrl = new AbortController()
    getVereinbarungsvorschlag(a, ctrl.signal).then((x) => { setV(x); setBis(x.gueltigBis ?? ''); setPositionen(x.zeilen.filter((z) => z.befund === 'Moeglich' && !z.bestehend?.length).map((z) => z.position)) }, (e: unknown) => { if (!ctrl.signal.aborted) setLaden(fehlertext(e)) })
    return () => ctrl.abort()
  }, [a])
  const verdraengt = (v?.zeilen ?? []).filter((z) => positionen.includes(z.position)).flatMap((z) => (z.bestehend ?? []).map((b) => b.nummer))
  return (
    <Rahmen id="va-vereinbarung" titel={`Preise aus Angebot ${angebotskennung(a)} vereinbaren`} text="Bestellt der Kunde wieder, gelten diese Preise vor Preisliste und Kalkulation." meldung={meldung ?? laden} aktion="Vereinbaren" laeuft={laeuft || positionen.length === 0} onAbbruch={onAbbruch}
      onSenden={() => void sende(async () => {
        const { zeilen } = await legeVereinbarungenAn(a, positionen, bis || null, verdraengt)
        onFertig(zeilen.flatMap((z) => (z.vereinbarung ? [z.vereinbarung] : [])), zeilen.flatMap((z) => (z.vereinbarung && z.wartetAufFreigabe ? [z.vereinbarung] : [])))
      })}>
      <fieldset className="tw-va-wahl" data-startfokus tabIndex={-1}>
        <legend className="tw-label">Bestellte Teile</legend>
        {v?.zeilen.map((z) => (
          <div key={z.position}>
            <label className="tw-check"><input type="checkbox" disabled={z.befund !== 'Moeglich'} checked={positionen.includes(z.position)} onChange={(e) => { const angehakt = e.target.checked; setPositionen((x) => (angehakt ? [...x, z.position] : x.filter((n) => n !== z.position))) }} />{`${z.position} ${z.bezeichnung}, Artikel ${z.artikel}${z.index ? ` Index ${z.index}` : ''}`}</label>
            <p className="tw-caption">{z.stufen.map((s) => `ab ${feldwert(s.abMenge)}: ${formatNumber(s.preis)}`).join(', ')}{z.preismenge === 1 ? '' : ` je ${jeText(z.preismenge, z.einheit)}`}</p>
            {z.vereinbarung ? <p className="tw-caption">Schon vereinbart: <a className="tw-link" href={hrefFor({ page: 'vereinbarung', nummer: z.vereinbarung })}>{z.vereinbarung}</a></p> : null}
            {(z.bestehend ?? []).map((b) => <Bestehend key={b.nummer} b={b} position={z.position} je={z.preismenge} />)}
            {z.freigabehinweis ? <p className="tw-va-hinweis">{z.freigabehinweis}</p> : null}
            {[...z.fehler, ...(z.bestehend?.length ? z.hinweise.filter((t) => !z.bestehend?.some((b) => t.startsWith(b.nummer))) : z.hinweise)].map((t) => <p key={t} className="tw-va-hinweis">{t}</p>)}
          </div>
        ))}
        {v?.zeilen.length === 0 ? <p className="tw-muted">Hier gibt es nichts zu vereinbaren: Es braucht einen Kunden im Stamm und ein bestelltes Teil mit Artikel.</p> : null}
        {fehler.positionen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.positionen}</p> : null}
      </fieldset>
      <Field id="va-vbis" label="Gültig bis" error={fehler.gueltigBis} hint={`Ab ${v?.gueltigAb ? formatDate(v.gueltigAb) : 'der Bestellung'}; leer heißt unbefristet`}>
        <input id="va-vbis" className="tw-input" type="date" value={bis} onChange={(e) => setBis(e.target.value)} {...fieldAria('va-vbis', fehler.gueltigBis, 'h')} />
      </Field>
    </Rahmen>
  )
}
