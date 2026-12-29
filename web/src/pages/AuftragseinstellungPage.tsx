import { useEffect, useState } from 'react'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import type { Feldfehler } from '../lib/angebot'
import { ApiError, fehlertext } from '../lib/api'
import { getAuftragseinstellung, updateAuftragseinstellung, type Auftragseinstellung } from '../lib/auftrag'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { feldwert, parseNumber, zahlmeldung } from '../lib/format'
import type { Route } from '../lib/router'

type Zahlfeld = 'lieferzeitZuschnitt' | 'lieferzeitArtikel' | 'lieferzeitFertigteil' | 'steuersatz' | 'freigabeProzent' | 'freigabeFreiEuro'
type Schalter = 'selbstZuschnitt' | 'selbstArtikel' | 'endbetragAusweisen'
const FELDER: Readonly<Record<Zahlfeld, { label: string; einheit: string; hinweis?: string; leer?: boolean }>> = {
  lieferzeitZuschnitt: { label: 'Zuschnitte', einheit: 'Arbeitstage', leer: true },
  lieferzeitArtikel: { label: 'Lagerartikel', einheit: 'Arbeitstage', leer: true, hinweis: '0 heißt ab Lager' },
  lieferzeitFertigteil: { label: 'Teile nach Zeichnung', einheit: 'Arbeitstage', leer: true, hinweis: 'nur, wenn weder Angebot noch letzter Auftrag eine nennt' },
  steuersatz: { label: 'Umsatzsteuer', einheit: '%' },
  freigabeProzent: { label: 'Preis unter dem gefundenen um mehr als', einheit: '%' },
  freigabeFreiEuro: { label: 'Preis von Hand ohne Vergleich über', einheit: '€', hinweis: 'je Position; in fremder Währung immer' },
}
const NAMEN = Object.keys(FELDER) as Zahlfeld[]
const SCHALTER: readonly Schalter[] = ['selbstZuschnitt', 'selbstArtikel', 'endbetragAusweisen']
const alsText = (e: Auftragseinstellung) => Object.fromEntries(NAMEN.map((n) => [n, feldwert(e[n])])) as Record<Zahlfeld, string>
const alsSchalter = (e: Auftragseinstellung) => Object.fromEntries(SCHALTER.map((n) => [n, e[n]])) as Record<Schalter, boolean>

/** Aufträge einstellen (OVA1): übliche Lieferzeiten, wer Termine zusagt, Endbetrag; ohne Recht nur zum Lesen. */
export function AuftragseinstellungPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const pflegen = useDarf()('auftrag.einstellung.aendern')
  const [alt, setAlt] = useState<Auftragseinstellung | null>(null)
  const [texte, setTexte] = useState<Record<Zahlfeld, string> | null>(null)
  const [schalter, setSchalter] = useState<Record<Schalter, boolean>>({ selbstZuschnitt: true, selbstArtikel: true, endbetragAusweisen: false })
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string; neuLaden?: boolean } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [stand, setStand] = useState(0)
  const uebernimm = (e: Auftragseinstellung) => { setAlt(e); setTexte(alsText(e)); setSchalter(alsSchalter(e)); setFehler({}) }
  useEffect(() => {
    const ctrl = new AbortController()
    getAuftragseinstellung(ctrl.signal).then(uebernimm, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [stand])
  const geaendert = alt !== null && texte !== null && (JSON.stringify(texte) !== JSON.stringify(alsText(alt)) || SCHALTER.some((n) => schalter[n] !== alt[n]))
  const sichern = async () => {
    if (!alt || !texte || laeuft) return
    const falsch: Record<string, string> = {}
    // Ohne das Recht auf Preise fehlen die Grenzen in der Antwort; dann bleiben sie, wie sie sind.
    const werte = Object.fromEntries(NAMEN.filter((n) => alt[n] !== undefined).map((n) => {
      const text = texte[n].trim()
      const zahl = text ? parseNumber(text) : null
      if (zahl === null ? !FELDER[n].leer : Number.isNaN(zahl)) falsch[n] = zahl === null ? 'Bitte eine Zahl angeben.' : zahlmeldung(text, `„${text}“ ist keine Zahl.`)
      return [n, zahl]
    })) as Record<Zahlfeld, number | null>
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    setLaeuft(true)
    try {
      uebernimm(await updateAuftragseinstellung({ ...alt, ...schalter, ...werte } as Auftragseinstellung))
      setMeldung({ tone: 'positive', title: 'Einstellungen gesichert.', text: 'Sie gelten für jeden Auftrag, der noch nicht bestätigt ist.' })
    } catch (e) {
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
      else setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    } finally { setLaeuft(false) }
  }
  const feld = (n: Zahlfeld) => {
    const { label, einheit, hinweis, leer } = FELDER[n]
    return (
      <Field key={n} id={`ovo-${n}`} label={label} number unit={einheit} required={pflegen && !leer} error={fehler[n]} hint={hinweis}>
        <input id={`ovo-${n}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={10} readOnly={!pflegen} aria-required={(pflegen && !leer) || undefined} value={texte?.[n] ?? ''}
          onChange={(e) => { const wert = e.target.value; setTexte((t) => (t ? { ...t, [n]: wert } : t)); setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => k !== n))) }} {...fieldAria(`ovo-${n}`, fehler[n], hinweis)} />
      </Field>
    )
  }
  const haken = (n: Schalter, text: string) => <label className="tw-check"><input type="checkbox" disabled={!pflegen} checked={schalter[n]} onChange={(e) => { const angehakt = e.target.checked; setSchalter((s) => ({ ...s, [n]: angehakt })) }} />{text}</label>
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Aufträge einstellen</h1>
          <p className="tw-objhead-sub">Lieferzeiten, Terminzusage, Freigabe und Auftragsbestätigung für den ganzen Betrieb <span className="tw-mono">OVA1</span></p>
        </div>
        <div className="tw-objhead-actions"><button type="button" className="tw-btn" onClick={() => onOpen({ page: 'auftraege' })}>Aufträge</button></div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip> : null}
        {texte ? (
          <form className="tw-form" aria-label="Aufträge einstellen" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <Card title="Übliche Lieferzeit ab Bestätigung" id="card-ovo-lieferzeit"><div className="tw-form">
              <div className="tw-form-grid">{(['lieferzeitZuschnitt', 'lieferzeitArtikel', 'lieferzeitFertigteil'] as const).map(feld)}</div>
              <p className="tw-caption">Eine Lieferzeit an der Position geht vor. Leer heißt: Es gibt keinen Terminvorschlag.</p>
            </div></Card>
            <Card title="Wer den Termin zusagt" id="card-ovo-zusage"><div className="tw-form">
              {haken('selbstZuschnitt', 'Zuschnitte sagt der Vertrieb mit der Bestätigung selbst zu')}
              {haken('selbstArtikel', 'Lagerartikel sagt der Vertrieb mit der Bestätigung selbst zu')}
              <p className="tw-caption">Teile nach Zeichnung sagt immer die Arbeitsvorbereitung zu.</p>
            </div></Card>
            {alt?.freigabeProzent === undefined ? null : (
              <Card title="Wann eine zweite Person freigibt" id="card-ovo-freigabe"><div className="tw-form">
                <div className="tw-form-grid">{(['freigabeProzent', 'freigabeFreiEuro'] as const).map(feld)}</div>
                <p className="tw-caption">Eine andere Zahlungs- oder Lieferbedingung als vereinbart braucht immer eine Freigabe. Niemand gibt eigene Preise frei.</p>
              </div></Card>
            )}
            <Card title="Auftragsbestätigung" id="card-ovo-beleg"><div className="tw-form">
              <div className="tw-form-grid">{feld('steuersatz')}</div>
              {haken('endbetragAusweisen', 'Umsatzsteuer und Endbetrag zeigen')}
            </div></Card>
            {pflegen ? <div><button type="submit" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft}>Einstellungen sichern</button></div> : null}
          </form>
        ) : null}
      </div>
    </div>
  )
}
