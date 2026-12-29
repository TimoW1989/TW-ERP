import { useEffect, useState } from 'react'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { getAngebotseinstellung, updateAngebotseinstellung, type Angebotseinstellung, type Feldfehler } from '../lib/angebot'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { feldwert, parseNumber, preiswert, zahlmeldung } from '../lib/format'
import type { Route } from '../lib/router'

type Zahlfeld = 'gueltigkeitTage' | 'steuersatz' | 'freigabeAbWert' | 'freigabeAbNachlass' | 'freigabeAbFreiemPreis' | 'freigabeAbTagen' | 'nachfassenNachVersand' | 'nachfassenVorAblauf'
const FELDER: Readonly<Record<Zahlfeld, { label: string; einheit: string; hinweis?: string; betrag?: boolean; ganz?: boolean; leer?: boolean }>> = {
  freigabeAbWert: { label: 'Angebotswert über', einheit: '€', betrag: true, hinweis: 'Alternativen und Wunschpositionen zählen mit; in fremder Währung immer' },
  freigabeAbNachlass: { label: 'Nachlass über', einheit: '%', hinweis: 'gegenüber Kalkulation oder Preisliste, je Mengenzeile' },
  freigabeAbFreiemPreis: { label: 'Preis von Hand ohne Vergleich über', einheit: '€', betrag: true, leer: true, hinweis: 'je Mengenzeile, in fremder Währung immer; leer heißt nicht prüfen' },
  freigabeAbTagen: { label: 'Gültigkeit über', einheit: 'Tage', ganz: true },
  nachfassenNachVersand: { label: 'Nach dem Versand', einheit: 'Arbeitstage', ganz: true, hinweis: '0 heißt keine erste Aufgabe' },
  nachfassenVorAblauf: { label: 'Vor dem Ablauf', einheit: 'Arbeitstage', ganz: true },
  gueltigkeitTage: { label: 'Neue Angebote gelten', einheit: 'Tage', ganz: true },
  steuersatz: { label: 'Umsatzsteuer', einheit: '%' },
}
const NAMEN = Object.keys(FELDER) as Zahlfeld[]
const alsText = (e: Angebotseinstellung) => Object.fromEntries(NAMEN.map((n) => [n, FELDER[n].betrag && e[n] !== null ? preiswert(e[n]) : feldwert(e[n])])) as Record<Zahlfeld, string>

/** Angebote einstellen (OVA2): Freigabegrenzen, Nachfassen, Gültigkeit und Endbetrag; ohne Recht nur zum Lesen. */
export function AngebotseinstellungPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const pflegen = useDarf()('angebot.einstellung.aendern')
  const [alt, setAlt] = useState<Angebotseinstellung | null>(null)
  const [texte, setTexte] = useState<Record<Zahlfeld, string> | null>(null)
  const [schalter, setSchalter] = useState({ endbetragAusweisen: false, vierAugen: true })
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string; neuLaden?: boolean } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [stand, setStand] = useState(0)
  const uebernimm = (e: Angebotseinstellung) => { setAlt(e); setTexte(alsText(e)); setSchalter({ endbetragAusweisen: e.endbetragAusweisen, vierAugen: e.vierAugen }); setFehler({}) }
  useEffect(() => {
    const ctrl = new AbortController()
    getAngebotseinstellung(ctrl.signal).then(uebernimm, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [stand])
  const geaendert = alt !== null && texte !== null && (JSON.stringify(texte) !== JSON.stringify(alsText(alt)) || schalter.endbetragAusweisen !== alt.endbetragAusweisen || schalter.vierAugen !== alt.vierAugen)
  const sichern = async () => {
    if (!alt || !texte || laeuft) return
    const falsch: Record<string, string> = {}
    const werte = Object.fromEntries(NAMEN.map((n) => {
      const text = texte[n].trim()
      const zahl = text ? parseNumber(text) : null
      if (zahl === null ? !FELDER[n].leer : Number.isNaN(zahl) || (FELDER[n].ganz && !Number.isInteger(zahl))) falsch[n] = zahl === null ? 'Bitte eine Zahl angeben.' : zahlmeldung(text, FELDER[n].ganz ? 'Bitte eine ganze Zahl angeben.' : `„${text}“ ist keine Zahl.`)
      return [n, zahl]
    })) as Record<Zahlfeld, number | null>
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    setLaeuft(true)
    try {
      uebernimm(await updateAngebotseinstellung({ ...alt, ...schalter, ...werte } as Angebotseinstellung))
      setMeldung({ tone: 'positive', title: 'Einstellungen gesichert.', text: 'Freigabegrenzen gelten sofort, auch für offene Entwürfe; Fristen ab dem nächsten Versand.' })
    } catch (e) {
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
      else setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    } finally { setLaeuft(false) }
  }
  const feld = (n: Zahlfeld) => {
    const { label, einheit, hinweis, leer } = FELDER[n]
    return (
      <Field key={n} id={`ova-${n}`} label={label} number unit={einheit} required={pflegen && !leer} error={fehler[n]} hint={hinweis}>
        <input id={`ova-${n}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={15} readOnly={!pflegen} aria-required={(pflegen && !leer) || undefined} value={texte?.[n] ?? ''}
          onChange={(e) => { const wert = e.target.value; setTexte((t) => (t ? { ...t, [n]: wert } : t)); setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => k !== n))) }} {...fieldAria(`ova-${n}`, fehler[n], hinweis)} />
      </Field>
    )
  }
  const haken = (n: 'endbetragAusweisen' | 'vierAugen', text: string) => <label className="tw-check"><input type="checkbox" disabled={!pflegen} checked={schalter[n]} onChange={(e) => { const angehakt = e.target.checked; setSchalter((s) => ({ ...s, [n]: angehakt })) }} />{text}</label>
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Angebote einstellen</h1>
          <p className="tw-objhead-sub">Freigabe, Nachfassen und Gültigkeit für den ganzen Betrieb <span className="tw-mono">OVA2</span></p>
        </div>
        <div className="tw-objhead-actions"><button type="button" className="tw-btn" onClick={() => onOpen({ page: 'angebote-nachfassen' })}>Angebote nachfassen</button></div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip> : null}
        {texte ? (
          <form className="tw-form" aria-label="Angebote einstellen" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <Card title="Freigabe durch eine zweite Person" id="card-ova-freigabe"><div className="tw-form">
              <div className="tw-form-grid">{(['freigabeAbWert', 'freigabeAbNachlass', 'freigabeAbFreiemPreis', 'freigabeAbTagen'] as const).map(feld)}</div>
              {haken('vierAugen', 'Wer am Angebot mitgearbeitet hat, gibt es nicht frei')}
              <p className="tw-caption">Genau die Grenze ist noch frei. Unter der Preisgrenze und bei anderer Zahlungsbedingung als im Kundenstamm braucht es die Freigabe immer. Wer freigeben darf, steht in den Rollen.</p>
            </div></Card>
            <Card title="Nachfassen" id="card-ova-nachfassen"><div className="tw-form-grid">{(['nachfassenNachVersand', 'nachfassenVorAblauf'] as const).map(feld)}</div></Card>
            <Card title="Angebot" id="card-ova-angebot"><div className="tw-form">
              <div className="tw-form-grid">{(['gueltigkeitTage', 'steuersatz'] as const).map(feld)}</div>
              {haken('endbetragAusweisen', 'Umsatzsteuer und Endbetrag im Angebot zeigen')}
            </div></Card>
            {pflegen ? <div><button type="submit" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft}>Einstellungen sichern</button></div> : null}
          </form>
        ) : null}
      </div>
    </div>
  )
}
