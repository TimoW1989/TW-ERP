import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, anfrage, fehlertext, type Aenderung } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { formatCurrency, formatNumber, parseNumber, zahlmeldung } from '../lib/format'
import { zahlText } from '../lib/material'
import { betrag, BETRAG_FEHLER, deleteBedingung, getBedingungen, getPartnereinstellung, sichereBedingung, updatePartnereinstellung, type Bedingung, type Feldfehler, type Partnereinstellung } from '../lib/partner'
import { bestaetige } from '../lib/rueckfrage'

const ART: Readonly<Record<Bedingung['art'], string>> = { Zahlung: 'Zahlungsbedingungen', Lieferung: 'Lieferbedingungen' }
const beschreibung = (b: Bedingung) => (b.art === 'Lieferung' ? b.ort ?? '–' : [`${b.tageNetto ?? 0} Tage`, b.skontoProzent === null ? null : `${formatNumber(b.skontoProzent, 2)} % in ${b.skontoTage ?? 0} Tagen`].filter(Boolean).join(', '))

/** Zahlungs- und Lieferbedingungen (OBB8): kurzer Katalog je Mandant. Die Vorgabe bekommen neue Kunden von selbst. */
export function BedingungenPage() {
  const pflegen = useDarf()('partner.bedingung.aendern')
  const [alle, setAlle] = useState<Bedingung[] | null>(null)
  const [stand, setStand] = useState(0)
  const [offen, setOffen] = useState<{ art: Bedingung['art']; b: Bedingung | null } | null>(null)
  const [verlauf, setVerlauf] = useState<Bedingung | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getBedingungen(ctrl.signal).then(setAlle, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Bedingungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [stand])
  const loesche = async (b: Bedingung) => {
    if (!(await bestaetige({ titel: `Bedingung ${b.schluessel} löschen?`, text: b.bezeichnung, aktion: 'Löschen' }))) return
    try {
      await deleteBedingung(b)
      setVerlauf(null)
      setMeldung({ tone: 'positive', title: `Bedingung ${b.schluessel} gelöscht.`, text: b.bezeichnung })
      setStand((s) => s + 1)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
  }
  const vId = verlauf?.id
  const ladeVerlauf = useCallback((signal: AbortSignal) => anfrage<Aenderung[]>('GET', `/api/partner/bedingungen/${vId ?? ''}/aenderungen`, undefined, signal), [vId])
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Zahlungs- und Lieferbedingungen</h1>
          <p className="tw-objhead-sub">Vorgaben für Kunden, dazu der Mindestauftragswert; am Partner lässt sich beides ändern</p>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {(['Zahlung', 'Lieferung'] as const).map((art) => {
          const zeilen = alle?.filter((b) => b.art === art) ?? []
          return (
            <Card key={art} title={ART[art]} id={`card-bd-${art}`} actions={pflegen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setOffen({ art, b: null })}>{art === 'Zahlung' ? 'Zahlungsbedingung hinzufügen' : 'Lieferbedingung hinzufügen'}</button> : undefined}>
              <div className="tw-tabelle-region">
                <table className="tw-table" aria-labelledby={`card-bd-${art}`}>
                  <thead><tr><th scope="col">Schlüssel</th><th scope="col">Bezeichnung</th><th scope="col">{art === 'Zahlung' ? 'Ziel und Skonto' : 'Ort'}</th><th scope="col">Text auf dem Beleg</th><th scope="col" className="tw-end">Partner</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
                  <tbody>
                    {zeilen.map((b) => (
                      <tr key={b.id}>
                        <td className="tw-mono">{b.schluessel}</td>
                        <td className="tw-cell-wrap">{b.bezeichnung}{b.vorgabe ? <> <StatusBadge tone="information">Vorgabe</StatusBadge></> : null}{b.gesperrt ? <> <StatusBadge tone="negative">Gesperrt</StatusBadge></> : null}</td>
                        <td>{beschreibung(b)}</td>
                        <td className="tw-cell-wrap">{b.belegtext ?? '–'}</td>
                        <td className="tw-end">{b.verwendet}</td>
                        <td className="tw-end tw-nowrap">
                          <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Änderungen ${b.schluessel}`} aria-pressed={verlauf?.id === b.id} onClick={() => setVerlauf(verlauf?.id === b.id ? null : b)}>Änderungen</button>
                          {pflegen ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${b.schluessel} ändern`} onClick={() => setOffen({ art, b })}>Ändern</button> : null}
                          {pflegen ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${b.schluessel} löschen`} onClick={() => void loesche(b)}>Löschen</button> : null}
                        </td>
                      </tr>
                    ))}
                    {alle && zeilen.length === 0 ? <tr><td colSpan={6} className="tw-muted">Noch keine.</td></tr> : null}
                  </tbody>
                </table>
              </div>
            </Card>
          )
        })}
        <Mindestwertkarte pflegen={pflegen} />
        {verlauf ? <Aenderungen laden={ladeVerlauf} stand={`${verlauf.id}-${stand}`} /> : null}
      </div>
      {offen ? <Bedingungsdialog {...offen} onAbbruch={() => setOffen(null)} onFertig={(b) => { setOffen(null); setMeldung({ tone: 'positive', title: `Bedingung ${b.schluessel} gesichert.`, text: b.bezeichnung }); setStand((s) => s + 1) }} /> : null}
    </div>
  )
}

const ladeEinstellungsverlauf = (signal: AbortSignal) => anfrage<Aenderung[]>('GET', '/api/partner/einstellung/aenderungen', undefined, signal)

/** Standard für den Mindestauftragswert; Kunden ohne eigenen Wert folgen ihm sofort. */
function Mindestwertkarte({ pflegen }: { pflegen: boolean }) {
  const [e, setE] = useState<Partnereinstellung | null>(null)
  /** Eingabe; null = gesicherter Wert. So überschreibt das Laden nichts, was schon getippt ist. */
  const [eingabe, setEingabe] = useState<string | null>(null)
  const text = eingabe ?? (e ? betrag(e.mindestauftragswertEuro) : '')
  const [fehler, setFehler] = useState<string | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [verlauf, setVerlauf] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getPartnereinstellung(ctrl.signal).then(setE, (x: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Mindestauftragswert nicht geladen.', text: fehlertext(x) }) })
    return () => ctrl.abort()
  }, [])
  const sichern = async () => {
    if (!e) return
    const n = parseNumber(text)
    if (!text.trim() || Number.isNaN(n)) { mitFehlerfokus(() => setFehler(zahlmeldung(text, BETRAG_FEHLER))); return }
    try {
      const x = await updatePartnereinstellung({ mindestauftragswertEuro: n, version: e.version })
      setE(x)
      setEingabe(null)
      setFehler(null)
      setMeldung({ tone: 'positive', title: 'Standard gesichert.', text: 'Er gilt für alle Kunden ohne eigenen Wert.' })
    } catch (x) {
      const feld = x instanceof ApiError ? x.fields.mindestauftragswertEuro : undefined
      if (feld) mitFehlerfokus(() => setFehler(feld))
      else setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(x) })
    }
  }
  const hint = '0 = kein Mindestauftragswert. Gilt für alle Kunden ohne eigenen Wert'
  return (
    <>
      <Card title="Mindestauftragswert" id="card-bd-mindest" actions={<button type="button" className="tw-btn tw-btn-transparent" aria-label="Änderungen Mindestauftragswert" aria-pressed={verlauf} onClick={() => setVerlauf(!verlauf)}>Änderungen</button>}>
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {pflegen ? (
          <form className="tw-form-row tw-bd-mindest" noValidate onSubmit={(x) => { x.preventDefault(); void sichern() }}>
            <Field id="bd-mindest" label="Standard für Kunden (netto)" unit="€" number error={fehler} hint={hint}>
              <input id="bd-mindest" className="tw-input tw-input-end" inputMode="decimal" maxLength={15} autoComplete="off" value={text} onChange={(x) => { setEingabe(x.target.value); setFehler(null) }} {...fieldAria('bd-mindest', fehler, hint)} />
            </Field>
            <button type="submit" className="tw-btn" disabled={!e || text === betrag(e.mindestauftragswertEuro)}>Standard sichern</button>
          </form>
        ) : <p>{e ? `Standard für Kunden: ${formatCurrency(e.mindestauftragswertEuro)} netto` : null}</p>}
      </Card>
      {verlauf ? <Aenderungen laden={ladeEinstellungsverlauf} stand={`einstellung-${e?.version ?? 0}`} /> : null}
    </>
  )
}

function Bedingungsdialog({ art, b, onFertig, onAbbruch }: { art: Bedingung['art']; b: Bedingung | null; onFertig: (b: Bedingung) => void; onAbbruch: () => void }) {
  const zahlung = art === 'Zahlung'
  const [f, setF] = useState({
    schluessel: b?.schluessel ?? '', bezeichnung: b?.bezeichnung ?? '', tageNetto: zahlText(b?.tageNetto), skontoProzent: zahlText(b?.skontoProzent), skontoTage: zahlText(b?.skontoTage), ort: b?.ort ?? '',
    belegtext: b?.belegtext ?? '', belegtextEn: b?.belegtextEn ?? '', vorgabe: b?.vorgabe ?? false, gesperrt: b?.gesperrt ?? false,
  })
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  type Feld = Exclude<keyof typeof f, 'vorgabe' | 'gesperrt'>
  const sichern = async () => {
    const zahlen: Record<string, number | null> = {}
    const falsch: Record<string, string> = {}
    for (const k of ['tageNetto', 'skontoProzent', 'skontoTage'] as const) {
      const n = f[k].trim() ? parseNumber(f[k]) : null
      if (n !== null && (Number.isNaN(n) || (k !== 'skontoProzent' && !Number.isInteger(n)))) falsch[k] = zahlmeldung(f[k], 'Bitte eine Zahl angeben.')
      zahlen[k] = n
    }
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    try {
      onFertig(await sichereBedingung(b?.id ?? null, { ...f, ...zahlen, art, version: b?.version ?? 0 }))
    } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      setMeldung(fehlertext(e))
    }
  }
  const feld = (name: Feld, label: string, max: number, mehr: { unit?: string; wide?: boolean; required?: boolean; start?: boolean; fest?: boolean } = {}) => (
    <Field id={`bd-${name}`} label={label} unit={mehr.unit} number={mehr.unit !== undefined} wide={mehr.wide} required={mehr.required} error={fehler[name]}>
      <input id={`bd-${name}`} className={mehr.unit ? 'tw-input tw-input-end' : 'tw-input'} inputMode={mehr.unit ? 'decimal' : undefined} value={f[name]} maxLength={max} readOnly={mehr.fest} autoComplete="off" data-startfokus={mehr.start || undefined} aria-required={mehr.required || undefined}
        onChange={(e) => { const wert = e.target.value; setF((x) => ({ ...x, [name]: wert })) }} {...fieldAria(`bd-${name}`, fehler[name])} />
    </Field>
  )
  return (
    <Dialog id="bedingung" formular titel={b ? `${b.schluessel} ändern` : zahlung ? 'Zahlungsbedingung hinzufügen' : 'Lieferbedingung hinzufügen'} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          {feld('schluessel', 'Schlüssel', 10, { required: true, start: !b, fest: b !== null })}
          {feld('bezeichnung', 'Bezeichnung', 80, { required: true, start: b !== null })}
          {zahlung ? feld('tageNetto', 'Zahlungsziel', 3, { unit: 'Tage', required: true }) : feld('ort', 'Ort zur Klausel', 60, { wide: true })}
          {zahlung ? feld('skontoProzent', 'Skonto', 5, { unit: '%' }) : null}
          {zahlung ? feld('skontoTage', 'Skontofrist', 3, { unit: 'Tage' }) : null}
          {feld('belegtext', 'Text auf dem Beleg (Deutsch)', 200, { wide: true })}
          {feld('belegtextEn', 'Text auf dem Beleg (Englisch)', 200, { wide: true })}
        </div>
        <div className="tw-checks">
          <label className="tw-check"><input type="checkbox" checked={f.vorgabe} onChange={(e) => { const angehakt = e.target.checked; setF((x) => ({ ...x, vorgabe: angehakt })) }} />Vorgabe für neue Kunden</label>
          <label className="tw-check"><input type="checkbox" checked={f.gesperrt} onChange={(e) => { const angehakt = e.target.checked; setF((x) => ({ ...x, gesperrt: angehakt })) }} />gesperrt (nicht mehr wählbar)</label>
        </div>
        {fehler.vorgabe ? <p className="tw-msg tw-msg-error" role="alert">{fehler.vorgabe}</p> : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized">Sichern</button>
        </div>
      </form>
    </Dialog>
  )
}
