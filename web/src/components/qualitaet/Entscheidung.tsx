import { useRef, useState } from 'react'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { useDarf } from '../../lib/berechtigungen'
import { neuerSchluessel, stueck } from '../../lib/fertigung'
import { formatNumber } from '../../lib/format'
import { mitFehlerfokus } from '../../lib/fokus'
import { ENTSCHEID, entscheide, ERTEILEN, gruendeZu, sperreStueck, stueckzahl, type Befund, type Entscheidart } from '../../lib/qualitaet'
import { useUngesichert } from '../../lib/ungesichert'

/** Führt einen Schritt aus; false heißt abgelehnt, dann stehen die Feldfehler in `fehler`. */
export type Schritt = (was: (b: Befund) => Promise<Befund>, titel: string, ablehnen: string) => Promise<boolean>

/** Dieselbe Eingabe behält ihren Schlüssel: Nach einem Netzabbruch noch einmal gesendet, bucht sie nicht doppelt. */
function useEingabeschluessel() {
  const letzte = useRef({ inhalt: '', schluessel: '' })
  return (...inhalt: readonly unknown[]): string => {
    const text = JSON.stringify(inhalt)
    if (letzte.current.inhalt !== text) letzte.current = { inhalt: text, schluessel: neuerSchluessel() }
    return letzte.current.schluessel
  }
}

/** Was mit den Stück in Klärung geschieht. „In Ordnung“ ist ein Klick, Ausschuss und Nacharbeit sind Art und Grund, die Sonderfreigabe braucht einen Satz. */
export function Entscheidung({ b, laeuft, fehler, tue }: { b: Befund; laeuft: boolean; fehler: Readonly<Record<string, string>>; tue: Schritt }) {
  const darf = useDarf()
  const [art, setArt] = useState<'Nacharbeit' | 'Ausschuss' | 'Sonderfreigabe' | null>(null)
  const [menge, setMenge] = useState(b.menge === null ? '' : formatNumber(b.offen, 0))
  const [auflage, setAuflage] = useState('')
  const [eigene, setEigene] = useState<Readonly<Record<string, string>>>({})
  const schluessel = useEingabeschluessel()
  useUngesichert(auflage.trim() !== '')
  const falsch = { ...fehler, ...eigene }
  const sofort = b.alleinFreigeben && darf(ERTEILEN)
  const sende = async (wahl: Entscheidart, grund?: string) => {
    const n = b.menge === null ? null : stueckzahl(menge)
    const hier: Record<string, string> = {}
    if (b.menge !== null && (n === null || n > b.offen)) hier.menge = b.offen === 1 ? 'Offen ist ein Stück.' : `Von 1 bis ${formatNumber(b.offen, 0)} Stück.`
    if (wahl === 'Sonderfreigabe' && !auflage.trim()) hier.auflage = 'Bitte schreiben, was abweicht und unter welcher Auflage es weitergeht.'
    mitFehlerfokus(() => setEigene(hier))
    if (Object.keys(hier).length > 0) return
    const was = n === null ? '' : `${stueck(n)}: `
    const satz = wahl === 'Sonderfreigabe' ? auflage.trim() : undefined
    if (await tue((x) => entscheide(x, { schluessel: schluessel(wahl, n, grund, satz), art: wahl, menge: n, grund, auflage: satz }), wahl === 'Sonderfreigabe' && !sofort ? `${was}Sonderfreigabe ist beantragt.` : `${was}${ENTSCHEID[wahl]}.`, 'Nicht entschieden.')) {
      setArt(null)
      setAuflage('')
    }
  }
  const gruende = art === 'Nacharbeit' || art === 'Ausschuss' ? gruendeZu(b.gruende, art, b.fehlerart) : []
  return (
    <Card title="Entscheiden" id="card-qb-entscheiden">
      <div className="tw-form">
        {b.menge === null ? null : (
          <Field id="qb-menge" label="Stück" number short error={falsch.menge} hint={b.offen > 1 ? `Offen sind ${formatNumber(b.offen, 0)}; auch in Teilen` : undefined}>
            <input id="qb-menge" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={9} value={menge} onChange={(e) => { setMenge(e.target.value); setEigene({}) }} {...fieldAria('qb-menge', falsch.menge, b.offen > 1 ? 'hint' : undefined)} />
          </Field>
        )}
        <div className="tw-rm-knoepfe tw-qm-arten" role="group" aria-label="Was geschieht mit den Teilen?">
          <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => void sende('InOrdnung')}>In Ordnung</button>
          {(['Nacharbeit', 'Ausschuss', 'Sonderfreigabe'] as const).map((w) => <button key={w} type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} aria-expanded={art === w} onClick={() => setArt(art === w ? null : w)}>{ENTSCHEID[w]}</button>)}
        </div>
        {gruende.length > 0 ? (
          <div className="tw-qm-gruende">
            <p className="tw-rm-frage" id="qb-gruende">{`${art === 'Ausschuss' ? 'Ausschuss' : 'Nacharbeit'}: Grund antippen`}</p>
            <div className="tw-rm-knoepfe" role="group" aria-labelledby="qb-gruende">{gruende.map((g) => <button key={g.schluessel} type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => art && void sende(art, g.schluessel)}>{g.bezeichnung}</button>)}</div>
            {falsch.grund ? <p className="tw-msg tw-msg-error" role="alert">{falsch.grund}</p> : null}
          </div>
        ) : null}
        {art === 'Sonderfreigabe' ? (
          <form className="tw-form" aria-label="Sonderfreigabe" noValidate onSubmit={(e) => { e.preventDefault(); void sende('Sonderfreigabe') }}>
            <Field id="qb-auflage" label="Abweichung und Auflage" required wide error={falsch.auflage} hint={sofort ? 'Gilt sofort und bleibt als Nachweis am Befund' : 'Eine zweite Person gibt frei; so lange bleiben die Teile in Klärung'}>
              <textarea id="qb-auflage" className="tw-input tw-qm-text" rows={2} maxLength={300} aria-required="true" placeholder="z. B. Ø 0,02 zu groß, nur für Ersatzteile" value={auflage} onChange={(e) => { setAuflage(e.target.value); setEigene({}) }} {...fieldAria('qb-auflage', falsch.auflage, 'hint')} />
            </Field>
            <div><button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft}>{sofort ? 'Freigeben' : 'Freigabe beantragen'}</button></div>
          </form>
        ) : null}
      </div>
    </Card>
  )
}

/** Befund vom Störknopf oder ohne Menge: gute Stück, die vermutlich auch betroffen sind, in die Klärung nehmen. */
export function Stueckesperren({ b, laeuft, fehler, tue }: { b: Befund; laeuft: boolean; fehler: Readonly<Record<string, string>>; tue: Schritt }) {
  const [gang, setGang] = useState(b.arbeitsgaenge.find((g) => g.nummer === b.arbeitsgang)?.id ?? b.arbeitsgaenge.at(-1)?.id ?? '')
  const [menge, setMenge] = useState('')
  const [eigene, setEigene] = useState<string | null>(null)
  const schluessel = useEingabeschluessel()
  const hoechstens = b.arbeitsgaenge.find((g) => g.id === gang)?.gut ?? 0
  const sende = async () => {
    const n = stueckzahl(menge)
    if (n === null || n > hoechstens) { mitFehlerfokus(() => setEigene(`Von 1 bis ${formatNumber(hoechstens, 0)} Stück.`)); return }
    await tue((x) => sperreStueck(x, schluessel(gang, n), gang, n), `${stueck(n)} sind in Klärung.`, 'Nicht gesperrt.')
  }
  const fehlermeldung = eigene ?? fehler.menge
  return (
    <Card title="Gute Teile auch betroffen?" id="card-qb-sperrmenge">
      <form className="tw-form" aria-label="Teile sperren" noValidate onSubmit={(e) => { e.preventDefault(); void sende() }}>
        <div className="tw-form-grid">
          <Field id="qb-gang" label="Arbeitsgang" error={fehler.arbeitsgang}><Auswahlliste id="qb-gang" value={gang} eintraege={b.arbeitsgaenge.map((g) => ({ wert: g.id, text: `${g.nummer} ${g.bezeichnung}, ${stueck(g.gut)} gut` }))} onChange={(e) => { setGang(e.target.value); setEigene(null) }} {...fieldAria('qb-gang', fehler.arbeitsgang)} /></Field>
          <Field id="qb-sperrmenge" label="Stück" number error={fehlermeldung} hint="Sie kommen in die Klärung, bis entschieden ist"><input id="qb-sperrmenge" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={9} value={menge} onChange={(e) => { setMenge(e.target.value); setEigene(null) }} {...fieldAria('qb-sperrmenge', fehlermeldung, 'hint')} /></Field>
        </div>
        <div><button type="submit" className="tw-btn" disabled={laeuft || !menge.trim()}>In Klärung nehmen</button></div>
      </form>
    </Card>
  )
}
