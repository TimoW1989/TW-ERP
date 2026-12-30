import { Fragment, useEffect, useEffectEvent, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { ApiError, fehlertext } from '../lib/api'
import { sucheArtikelMitVorartikeln } from '../lib/auswahlsuche'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { abweichungstext, getKundenauftrag, legeAn, legeAusAuftragAn, mitIndex, type Fertigungsart, type Kundenauftrag, type Kundenposition } from '../lib/fertigung'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber, parseNumber } from '../lib/format'
import { hrefFor, type Route } from '../lib/router'
import { useUngesichert } from '../lib/ungesichert'

const ARTEN = [{ wert: 'Lager', text: 'Lager' }, { wert: 'Muster', text: 'Muster' }]
const SPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const LEER = { art: 'Lager', artikel: '', index: '', bezeichnung: '', menge: '', endtermin: '', bemerkung: '' }

/** Fertigungsauftrag anlegen (CO01): für Lager und Muster von Hand, für Kundenaufträge nur, was noch fehlt. */
export function FertigungsauftragAnlegenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const auftraege = useDarf()('auftrag.auftrag.sehen')
  const [form, setForm] = useState(LEER)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<{ titel: string; text: string } | null>(null)
  const [nummer, setNummer] = useState('')
  const [auftrag, setAuftrag] = useState<Kundenauftrag | null>(null)
  /** Position, zu der es schon Fertigungsaufträge gibt: Ein weiterer entsteht nur mit einer bestätigten Menge. */
  const [weiterer, setWeiterer] = useState<{ position: number; menge: string; fehler?: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const freigeben = useUngesichert(JSON.stringify(form) !== JSON.stringify(LEER))
  const setze = (teil: Partial<typeof LEER>) => { setForm((f) => ({ ...f, ...teil })); setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => !(k in teil)))) }
  /** `amFeld`: Eine Ablehnung steht an der Menge der Position, nicht oben und nicht am Feld „Menge“ für Lager und Muster. */
  const tue = async (was: () => Promise<void>, titel: string, amFeld?: (text: string, e: unknown) => Promise<void> | void) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try { await was() } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      const text = Object.values(felder).join(' ') || fehlertext(e)
      const hier = Object.keys(felder).some((k) => k in LEER)
      if (amFeld) await amFeld(text, e)
      else if (hier) mitFehlerfokus(() => setFehler(felder))
      else setMeldung({ titel, text })
    }
    setLaeuft(false)
  }
  const suche = () => tue(async () => { setWeiterer(null); if (nummer.trim()) setAuftrag(await getKundenauftrag(nummer.trim())) }, 'Kundenauftrag nicht gefunden.')
  const alle = (a: Kundenauftrag) => tue(async () => {
    const { angelegt } = await legeAusAuftragAn(a.nummer)
    if (angelegt.length === 1 && angelegt[0]) { onOpen({ page: 'fertigungsauftrag', nummer: angelegt[0] }); return }
    setAuftrag(await getKundenauftrag(a.nummer))
    if (angelegt.length === 0) setMeldung({ titel: 'Nichts angelegt.', text: 'Zu jeder Position, die gefertigt wird, gibt es schon einen Fertigungsauftrag.' })
  }, 'Nichts angelegt.')
  const vorschlag = (p: Kundenposition) => (p.rest > 0 ? formatNumber(Math.ceil(p.rest), 0) : '')
  const eine = (a: Kundenauftrag, p: Kundenposition, menge: number) => tue(async () => {
    const x = await legeAn({ art: 'Kunde', auftrag: a.nummer, position: p.position, menge, bekannt: p.fertigungsauftraege, bestellt: p.menge })
    onOpen({ page: 'fertigungsauftrag', nummer: x.nummer })
  }, 'Fertigungsauftrag nicht angelegt.', async (text, e) => {
    const offen = weiterer?.position === p.position
    // Inzwischen geändert: neu laden, damit Rest und Hinweis stimmen; eine getippte Menge bleibt stehen.
    const neu = e instanceof ApiError && e.status === 409 ? await getKundenauftrag(a.nummer).catch(() => null) : null
    const da = neu?.positionen.find((x) => x.position === p.position)
    if ((!offen && !da) || (neu && !da?.fertigbar)) { if (neu) setAuftrag(neu); setWeiterer(null); setMeldung({ titel: 'Fertigungsauftrag nicht angelegt.', text }); return }
    mitFehlerfokus(() => {
      if (neu) setAuftrag(neu)
      setWeiterer((w) => ({ position: p.position, menge: offen && w ? w.menge : vorschlag(da ?? p), fehler: text }))
    })
  })
  const beginnen = (a: Kundenauftrag, p: Kundenposition) => {
    if (p.fertigungsauftraege.length === 0 && p.rest > 0) void eine(a, p, Math.ceil(p.rest))
    else setWeiterer({ position: p.position, menge: vorschlag(p) })
  }
  const weiterenAnlegen = () => {
    const p = auftrag?.positionen.find((x) => x.position === weiterer?.position)
    if (!auftrag || !p || !weiterer) return
    const menge = parseNumber(weiterer.menge)
    if (Number.isInteger(menge) && menge >= 1) void eine(auftrag, p, menge)
    else mitFehlerfokus(() => setWeiterer({ ...weiterer, fehler: 'Bitte eine ganze Zahl ab 1.' }))
  }
  const deckt = (p: Kundenposition) => p.rest > 0 ? (p.fertigungsauftraege.length > 0 ? `So viel fehlt noch neben ${p.fertigungsauftraege.join(', ')}.` : 'So viel fehlt noch.')
    : p.fertigungsauftraege.length > 0 ? `Schon gedeckt durch ${p.fertigungsauftraege.join(', ')}. Nur ausfüllen, wenn Sie bewusst mehr fertigen.` : 'Schon geliefert. Nur ausfüllen, wenn Sie bewusst mehr fertigen.'
  const anlegen = () => tue(async () => {
    const menge = parseNumber(form.menge)
    const falsch: Record<string, string> = {}
    if (!Number.isInteger(menge) || menge < 1) falsch.menge = 'Bitte eine ganze Zahl ab 1.'
    if (!form.artikel.trim() && !form.bezeichnung.trim()) falsch.bezeichnung = 'Ohne Artikel bitte das Teil benennen.'
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    const x = await legeAn({ art: form.art as Fertigungsart, artikel: form.artikel.trim() || undefined, index: form.index.trim() || undefined, bezeichnung: form.bezeichnung.trim() || undefined, menge, endtermin: form.endtermin || undefined, bemerkung: form.bemerkung.trim() || undefined })
    freigeben()
    onOpen({ page: 'fertigungsauftrag', nummer: x.nummer })
  }, 'Fertigungsauftrag nicht angelegt.')
  const feld = (name: 'index' | 'bezeichnung' | 'menge' | 'endtermin' | 'bemerkung', label: string, x: { max?: number; hint?: string; required?: boolean; type?: string; number?: boolean; wide?: boolean } = {}) => (
    <Field id={`fn-${name}`} label={label} error={fehler[name]} hint={x.hint} required={x.required} number={x.number} unit={x.number ? 'St' : undefined} wide={x.wide}>
      <input id={`fn-${name}`} className={x.number ? 'tw-input tw-input-end' : 'tw-input'} type={x.type} inputMode={x.number ? 'decimal' : undefined} maxLength={x.max} autoComplete="off" aria-required={x.required || undefined} value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`fn-${name}`, fehler[name], x.hint)} />
    </Field>
  )
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen({ page: 'fertigungsauftraege' }) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); if (weiterer) weiterenAnlegen(); else void anlegen() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const fehlt = auftrag?.positionen.some((p) => p.fertigbar && !p.ohne && p.rest > 0)
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Fertigungsauftrag anlegen</h1>
          <p className="tw-objhead-sub">Arbeitsplan und Material kommen aus der Kalkulation des Teils</p>
        </div>
        <div className="tw-objhead-actions"><button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'fertigungsauftraege' })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button></div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone="negative" title={meldung.titel} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip></div> : null}
      </header>
      <div className="tw-listbody">
        <Card title="Für Lager oder Muster" id="fn-teil">
          <form className="tw-form" aria-label="Fertigungsauftrag" noValidate onSubmit={(e) => { e.preventDefault(); void anlegen() }}>
            <div className="tw-form-grid tw-va-kopf">
              <Field id="fn-artikel" label="Artikel" error={fehler.artikel}><Auswahlliste id="fn-artikel" freitext lade={sucheArtikelMitVorartikeln} spalten={SPALTEN} value={form.artikel} maxLength={40} placeholder="Nummer oder Suchwort" keineTreffer="Kein Artikel gefunden." onChange={(e) => setze({ artikel: e.target.value })} {...fieldAria('fn-artikel', fehler.artikel)} /></Field>
              {feld('index', 'Index', { max: 20, hint: 'Leer heißt: der aktuelle' })}
              {feld('menge', 'Menge', { max: 12, number: true, required: true })}
              {feld('endtermin', 'Endtermin', { type: 'date' })}
              <Field id="fn-art" label="Wofür" error={fehler.art}><Auswahlliste id="fn-art" value={form.art} eintraege={ARTEN} onChange={(e) => setze({ art: e.target.value })} /></Field>
              {form.artikel.trim() ? null : feld('bezeichnung', 'Bezeichnung', { max: 200, hint: 'Nur ohne Artikel' })}
              {feld('bemerkung', 'Bemerkung für die Werkstatt', { max: 1000, wide: true })}
            </div>
            <div><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Anlegen</button></div>
          </form>
        </Card>
        {auftraege ? (
          <Card title="Für einen Kundenauftrag" id="fn-auftrag">
            <form className="tw-form-row tw-fa-suche" aria-label="Kundenauftrag suchen" noValidate onSubmit={(e) => { e.preventDefault(); void suche() }}>
              <Field id="fn-nummer" label="Nummer des Kundenauftrags"><input id="fn-nummer" className="tw-input" autoComplete="off" maxLength={20} value={nummer} onChange={(e) => { setNummer(e.target.value); setAuftrag(null); setWeiterer(null) }} /></Field>
              <button type="submit" className="tw-btn" disabled={laeuft || !nummer.trim()}>Positionen zeigen</button>
              {auftrag && fehlt ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void alle(auftrag)}>Alle fehlenden anlegen</button> : null}
            </form>
            {auftrag ? (
              <div className="tw-tabelle-region">
                <table className="tw-table tw-fa-positionen" aria-label={`Positionen des Auftrags ${auftrag.nummer}`}>
                  <thead><tr><th scope="col">Pos.</th><th scope="col">Teil</th><th scope="col" className="tw-end">Menge</th><th scope="col">Termin</th><th scope="col">Fertigungsauftrag</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
                  <tbody>
                    {auftrag.positionen.map((p) => (
                      <Fragment key={p.position}>
                      <tr>
                        <td className="tw-mono">{p.position}</td>
                        <td className="tw-cell-wrap">{p.bezeichnung}<span className="tw-caption tw-vo-unten">{mitIndex(p.artikel, p.index)}</span></td>
                        <td className="tw-end">{formatNumber(p.menge, 0)}</td>
                        <td>{p.termin ? formatDate(p.termin) : '–'}</td>
                        <td>{p.fertigungsauftraege.length === 0 ? (p.ohne ? 'nicht nötig' : p.fertigbar ? 'fehlt' : 'wird nicht gefertigt') : p.fertigungsauftraege.map((n) => <a key={n} className="tw-link tw-mono tw-fa-nummer" href={hrefFor({ page: 'fertigungsauftrag', nummer: n })}>{n}</a>)}{p.abweichung === 0 ? null : <span className="tw-caption tw-vo-unten">{abweichungstext(p.abweichung)}</span>}</td>
                        <td className="tw-end tw-fa-anlegen">{p.fertigbar ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} aria-label={`${p.fertigungsauftraege.length > 0 ? 'Weiteren anlegen' : 'Anlegen'} für Position ${p.position}`} aria-expanded={p.fertigungsauftraege.length > 0 ? weiterer?.position === p.position : undefined} onClick={() => beginnen(auftrag, p)}>{p.fertigungsauftraege.length > 0 ? 'Weiteren anlegen' : 'Anlegen'}</button> : null}</td>
                      </tr>
                      {weiterer?.position === p.position ? (
                        <tr className="tw-fa-weitere">
                          <td colSpan={6}>
                            <form className="tw-form-row" aria-label={`Weiterer Fertigungsauftrag für Position ${p.position}`} noValidate onSubmit={(e) => { e.preventDefault(); weiterenAnlegen() }}>
                              <Field id="fn-weitere" label={`Menge für Position ${p.position}`} number unit="St" required error={weiterer.fehler} hint={deckt(p)}>
                                <input id="fn-weitere" className="tw-input tw-input-end" inputMode="decimal" maxLength={12} autoComplete="off" autoFocus aria-required value={weiterer.menge} onChange={(e) => setWeiterer({ position: p.position, menge: e.target.value })} {...fieldAria('fn-weitere', weiterer.fehler, deckt(p))} />
                              </Field>
                              <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>{p.fertigungsauftraege.length > 0 ? 'Weiteren anlegen' : 'Anlegen'}</button>
                              <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => setWeiterer(null)}>Abbrechen</button>
                            </form>
                          </td>
                        </tr>
                      ) : null}
                      </Fragment>
                    ))}
                  </tbody>
                </table>
              </div>
            ) : null}
          </Card>
        ) : null}
      </div>
    </div>
  )
}
