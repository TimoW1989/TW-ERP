import { useState } from 'react'
import { Auswahlliste, type Auswahltreffer } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { Partnerwahl } from '../partner/Partnerwahl'
import { ApiError, anfrage, fehlertext } from '../../lib/api'
import { neuerSchluessel } from '../../lib/fertigung'
import { mitFehlerfokus } from '../../lib/fokus'
import { reklamationUrl, reklamiere, RICHTUNG, type Befund, type Reklamationsseite, type Richtung } from '../../lib/qualitaet'

const WAHL: readonly { wert: Richtung | 'Vorhanden'; text: string }[] = [{ wert: 'Lieferant', text: 'An den Lieferanten' }, { wert: 'Kunde', text: 'Vom Kunden' }, { wert: 'Intern', text: 'Intern' }, { wert: 'Vorhanden', text: 'Zu einer vorhandenen' }]
const SPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Von oder an' }, { kopf: 'Worum es geht', gedaempft: true }]
const sucheOffene = async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
  const l = await anfrage<Reklamationsseite>('GET', reklamationUrl({ suche, groesse: 20 }), undefined, signal)
  return { eintraege: l.zeilen.map((z) => ({ wert: z.nummer, text: z.nummer, zellen: [z.nummer, z.partnername ?? RICHTUNG[z.richtung], z.fehler ?? '–'] })), treffer: l.treffer }
}

/** Aus dem Befund wird eine Reklamation, oder er kommt zu einer dazu. Teil, Menge und Fehler gehen mit; einzutragen ist nur, wen es betrifft. */
export function Reklamationswahl({ b, onFertig, onAbbruch }: { b: Befund; onFertig: (nummer: string) => void; onAbbruch: () => void }) {
  const [art, setArt] = useState<Richtung | 'Vorhanden'>(b.verursacher === 'Lieferant' ? 'Lieferant' : 'Intern')
  const [partner, setPartner] = useState('')
  const [nummer, setNummer] = useState('')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [schluessel] = useState(neuerSchluessel)
  const aussen = art === 'Kunde' || art === 'Lieferant'
  const sichern = async () => {
    if (laeuft) return
    if (aussen && !partner) { mitFehlerfokus(() => setFehler({ partner: art === 'Kunde' ? 'Bitte den Kunden wählen.' : 'Bitte den Lieferanten wählen.' })); return }
    if (art === 'Vorhanden' && !nummer) { mitFehlerfokus(() => setFehler({ nummer: 'Bitte die Reklamation wählen.' })); return }
    setLaeuft(true)
    setMeldung(null)
    try { onFertig((await reklamiere(b, schluessel, art === 'Vorhanden' ? { nummer } : { richtung: art, ...(aussen ? { partner } : {}) })).nummer) } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFehler(felder))
      else setMeldung(fehlertext(e))
      setLaeuft(false)
    }
  }
  return (
    <Dialog id="qb-reklamation" formular titel={`Reklamation zu ${b.nummer}`} onAbbruch={onAbbruch}>
      <form className="tw-form" aria-label="Reklamation" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht angelegt.">{meldung}</MessageStrip> : null}
        <fieldset className="tw-rm-toepfe"><legend>Wohin?</legend>
          {WAHL.map((w) => <label key={w.wert} className="tw-rm-topf"><input type="radio" name="qb-richtung" data-startfokus={art === w.wert || undefined} checked={art === w.wert} onChange={() => { setArt(w.wert); setPartner(''); setFehler({}) }} />{w.text}</label>)}
        </fieldset>
        {aussen ? <Partnerwahl key={art} id="qb-partner" label={art} rolle={art} required value={partner} onChange={(w) => { setPartner(w); setFehler({}) }} error={fehler.partner} /> : null}
        {art === 'Vorhanden' ? <Field id="qb-vorhanden" label="Offene Reklamation" required error={fehler.nummer}><Auswahlliste id="qb-vorhanden" lade={sucheOffene} spalten={SPALTEN} value={nummer} placeholder="Nummer oder Firma" keineTreffer="Keine offene Reklamation gefunden." onChange={(e) => { setNummer(e.target.value); setFehler({}) }} {...fieldAria('qb-vorhanden', fehler.nummer)} /></Field> : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>{art === 'Vorhanden' ? 'Zuordnen' : 'Anlegen'}</button>
        </div>
      </form>
    </Dialog>
  )
}
