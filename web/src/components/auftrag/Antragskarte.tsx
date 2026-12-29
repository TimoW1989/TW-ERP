import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { teileVon, WARTESTELLE, type Auftrag, type Wartestelle } from '../../lib/auftrag'
import { aenderungsvorschauUrl, auftragAenderbar, bestaetigeAenderung, gibAenderungFrei, meldeStand, verwirfAenderung, type Standtermin } from '../../lib/auftragAenderung'
import { formatDate, formatTag } from '../../lib/datum'
import { feldwert } from '../../lib/format'
import { bestaetige } from '../../lib/rueckfrage'
import { useUngesichert } from '../../lib/ungesichert'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { StatusBadge } from '../StatusBadge'
import { Aenderungspunkte } from './Aenderungskarte'
import { Aenderungsvergleich } from './Aenderungsvergleich'

interface Eingabe { termin?: string; grund?: string }

/** Offener Änderungsantrag: Der Auftrag gilt weiter wie bestätigt. Die Arbeitsvorbereitung nennt hier Stand und Termine, eine zweite Person gibt Preise frei. */
export function Antragskarte({ a, preise, aendern, verwerfen, zusagen, betont, onBearbeiten, onFertig, onGemeldet, onMelde }: {
  a: Auftrag
  preise: boolean
  aendern: boolean
  /** Geht auch noch, wenn inzwischen alles geliefert ist; sonst bliebe der Antrag für immer offen. */
  verwerfen: boolean
  zusagen: boolean
  /** Der nächste Schritt ist hier und nicht an anderer Stelle der Seite offen. */
  betont: boolean
  onBearbeiten: () => void
  onFertig: (x: Auftrag, titel: string) => void
  /** Stand und Termine sind genannt; wer viele Aufträge klärt, geht gleich weiter. */
  onGemeldet: (x: Auftrag) => void
  onMelde: (e: unknown, titel: string) => void
}) {
  const x = a.aenderung
  const [stand, setStand] = useState('')
  const [termine, setTermine] = useState<Readonly<Record<string, Eingabe>>>({})
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const freigeben = useUngesichert(stand !== '' || Object.keys(termine).length > 0)
  if (!x) return null
  const tu = async (was: () => Promise<Auftrag>, titel: string, nicht: string, danach: (x: Auftrag) => void = (y) => onFertig(y, titel)) => {
    if (laeuft) return
    setLaeuft(true)
    setFehler(null)
    try { const y = await was(); freigeben(); danach(y) } catch (e) {
      if (e instanceof ApiError && e.status === 400) setFehler(Object.values(e.fields).join(' ') || fehlertext(e))
      else onMelde(e, nicht)
    }
    setLaeuft(false)
  }
  const fragtAv = zusagen && x.brauchtStand && !x.standVon
  const teile = x.positionen.filter((p) => !p.storno && p.position.art !== 'Einmalkosten' && p.position.art !== 'Text').flatMap((p) => teileVon(p.position).filter((t) => !t.erledigt).map((t) => ({ p: p.position, t, key: `${p.position.nummer}/${t.nummer}` })))
  const nenne = () => tu(() => meldeStand(a, stand, teile.flatMap(({ p, t, key }): Standtermin[] => { const e = termine[key]; const termin = e?.termin ?? (e?.grund ? t.bestaetigterTermin ?? t.vorschlag : null); return termin ? [{ position: p.nummer, einteilung: t.nummer, termin, grund: e?.grund?.trim() || null }] : [] })), 'Stand und Termine gemeldet.', 'Stand nicht gemeldet.', onGemeldet)
  const geliefert = x.positionen.some((p) => teileVon(p.position).some((t) => t.geliefert > 0))
  const bestaetigeNun = async () => {
    if (x.storno && !(await bestaetige({ titel: 'Storno bestätigen?', text: 'Das lässt sich nicht zurücknehmen. Will der Kunde die Ware doch, ist es eine neue Position.', aktion: 'Stornieren' }))) return
    await tu(() => bestaetigeAenderung(a), 'Änderung bestätigt.', 'Änderung nicht bestätigt.')
  }
  // Betont ist nur, was „bei:“ als Nächstes nennt; freigeben geht auch schon vorher.
  const dran = (stelle: Wartestelle) => `tw-btn${betont && x.wartetAuf === stelle ? ' tw-btn-emphasized' : ''}`
  const fertig = x.darfBestaetigen && x.offen.length === 0
  return (
    <Card title="Änderung, noch nicht bestätigt" id="card-vo-antrag" actions={x.wartetAuf ? <StatusBadge tone="warning">{`bei: ${WARTESTELLE[x.wartetAuf]}`}</StatusBadge> : undefined}>
      <div className="tw-vo-inhalt">
        <p className="tw-caption" data-tag>{`${x.ausloeser === 'Kunde' ? 'Wunsch des Kunden' : 'Von uns'}, erfasst von ${x.von}${x.am ? ` ${formatTag(x.am)}` : ''}${x.grund ? `: ${x.grund}` : ''}. Bis zur Bestätigung gilt der bisherige Stand.`}</p>
        <Aenderungsvergleich titel="Was sich ändert" zeilen={x.vergleich} waehrung={a.waehrung} einheit={(k) => [...a.positionen, ...x.positionen.map((p) => p.position)].find((p) => p.einheit === k)?.einheitText ?? k} />
        {x.standVon ? <p>{`Stand der Fertigung: ${x.fertigungsstand ?? ''} `}<span className="tw-caption" data-tag>{`${x.standVon}${x.standAm ? `, ${formatTag(x.standAm)}` : ''}`}</span></p> : null}
        {x.freigabeVon && !x.freigabepflichtig ? <p className="tw-caption" data-tag>{`Freigegeben von ${x.freigabeVon}${x.freigabeAm ? ` ${formatTag(x.freigabeAm)}` : ''}`}</p> : null}
        <Aenderungspunkte x={x} preise={preise} grenzenstand={a.grenzenstand} />
        {aendern && x.storno && x.wartetAuf === 'Freigabe' && !x.freigabepflichtig && !x.darfBestaetigen ? <p>Den Storno bestätigt, wer stornieren darf; ab Werk die Verwaltung.</p> : null}
        {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
        {fragtAv ? (
          <form className="tw-form tw-vo-stand" aria-label="Stand der Fertigung" noValidate onSubmit={(e) => { e.preventDefault(); void nenne() }}>
            <Field id="vo-stand" label="Was ist schon gefertigt oder beschafft?" hint={`Leer heißt: Stand aus den Rückmeldungen, sonst „${geliefert ? 'Teilweise geliefert' : 'Noch nicht begonnen'}“`}><input id="vo-stand" className="tw-input" maxLength={1000} autoComplete="off" value={stand} onChange={(e) => setStand(e.target.value)} {...fieldAria('vo-stand', undefined, 'h')} /></Field>
            {teile.map(({ p, t, key }) => {
              const wer = `Position ${p.nummer}${teileVon(p).length > 1 ? `, ${feldwert(t.menge)} ${p.einheitText}` : ''}`
              // Vor dem frühesten Termin geht es wie vor der ersten Bestätigung nur mit Grund.
              const hinweis = t.fruehester && (termine[key]?.termin ?? '') < t.fruehester ? 'Grund für den frühen Termin' : 'Hinweis an den Vertrieb'
              const setze = (teil: Eingabe) => setTermine((alt) => ({ ...alt, [key]: { ...alt[key], ...teil } }))
              return (
                <div key={key} className="tw-vo-grund">
                  <label className="tw-label tw-vo-tage">{`Versand ${wer}`}<input type="date" className="tw-input-cell" value={termine[key]?.termin ?? t.bestaetigterTermin ?? t.vorschlag ?? ''} onChange={(e) => setze({ termin: e.target.value })} /></label>
                  {termine[key]?.termin ? <label className="tw-label">{hinweis}<input className="tw-input-cell" maxLength={200} autoComplete="off" aria-label={`${hinweis}, ${wer}`} value={termine[key]?.grund ?? ''} onChange={(e) => setze({ grund: e.target.value })} /></label> : null}
                  {t.wunschtermin || t.fruehester ? <span className="tw-caption">{[t.wunschtermin ? `gewünscht ${formatDate(t.wunschtermin)}` : '', t.fruehester ? `frühestens ${formatDate(t.fruehester)}` : ''].filter(Boolean).join(', ')}</span> : null}
                </div>
              )
            })}
            <button type="submit" className={dran('Arbeitsvorbereitung')} disabled={laeuft}>{teile.length > 0 ? 'Stand und Termine melden' : 'Stand melden'}</button>
          </form>
        ) : null}
        <div className="tw-vo-knoepfe">
          {x.darfFreigeben ? <button type="button" className={dran('Freigabe')} disabled={laeuft} onClick={() => void tu(() => gibAenderungFrei(a), 'Änderung freigegeben.', 'Nicht freigegeben.')}>Änderung freigeben</button> : null}
          {fertig ? <button type="button" className={dran(x.storno ? 'Freigabe' : 'Vertrieb')} disabled={laeuft} onClick={() => void bestaetigeNun()}>Änderung bestätigen</button> : null}
          {aendern ? <button type="button" className="tw-btn" disabled={laeuft} onClick={onBearbeiten}>Bearbeiten</button> : null}
          {preise && a.belegfaehig && auftragAenderbar(a) ? <a className="tw-btn" href={aenderungsvorschauUrl(a)} target="_blank" rel="noreferrer">Vorschau</a> : null}
          {verwerfen ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void bestaetige({ titel: 'Änderung verwerfen?', text: 'Der Auftrag bleibt, wie er bestätigt ist.', aktion: 'Verwerfen' }).then((ja) => (ja ? tu(() => verwirfAenderung(a), 'Änderung verworfen.', 'Nicht verworfen.') : undefined))}>Verwerfen …</button> : null}
        </div>
      </div>
    </Card>
  )
}
