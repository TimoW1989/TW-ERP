import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Massnahmenkarte } from '../components/qualitaet/Massnahmenkarte'
import { Rueckfragenkarte } from '../components/Rueckfragenkarte'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext, ungewiss } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag } from '../lib/datum'
import { inhaltUrl } from '../lib/dokumente'
import { mitIndex, stueck } from '../lib/fertigung'
import { mitFehlerfokus } from '../lib/fokus'
import { formatCurrency } from '../lib/format'
import {
  aendereReklamation, BEFUNDSTATUS, BERICHT, berichtUrl, getReklamation, getReklamationsaenderungen, gibBerichtAus, KOSTEN, LEERE_REKLAMATION, oeffneWieder, PARTNER, REKLAMATION, reklamationseingabe, reklamationsformAus, REKLAMATIONSSTATUS, RICHTUNG, schliesseAb,
  type Reklamation, type Reklamationsform,
} from '../lib/qualitaet'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text?: string; neuLaden?: boolean; bericht?: string }

/** Eine Reklamation (QM02, QM03): Ursache, Maßnahmen und Antwort. Der 8D-Bericht entsteht aus dem, was hier steht. */
export function ReklamationPage({ nummer, nurAnzeigen, onOpen }: { nummer: string; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const [r, setR] = useState<Reklamation | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Reklamationsform>(() => LEERE_REKLAMATION)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [stoss, setStoss] = useState(0)
  const [abschluss, setAbschluss] = useState(false)
  const uebernimm = useCallback((x: Reklamation) => { setR(x); laden(reklamationsformAus(x)); setFehler({}) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getReklamation(nummer, ctrl.signal).then(uebernimm, (e: unknown) => {
      if (ctrl.signal.aborted) return
      const weg = e instanceof ApiError && e.status === 404
      setMeldung({ tone: 'negative', title: weg ? `Reklamation ${nummer} gibt es nicht.` : 'Reklamation nicht geladen.', text: weg ? 'Bitte die Nummer prüfen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [nummer, stoss, uebernimm])
  const fuehren = darf(REKLAMATION) && !nurAnzeigen
  const aenderbar = fuehren && r?.status === 'Offen'
  const mitKosten = darf(KOSTEN)
  const mitPartner = darf(PARTNER)
  useUngesichert(geaendert && aenderbar)
  const liste: Route = { page: 'qualitaetsliste', bereich: 'reklamationen', ...(nurAnzeigen ? { nurAnzeigen } : {}) }

  /** Offene Eingaben gehen vor jedem Schritt mit: Der Bericht soll zeigen, was auf der Seite steht. */
  const tue = async (was: (r: Reklamation) => Promise<Reklamation>, titel: string, ablehnen: string): Promise<boolean> => {
    if (laeuft || !r) return false
    const { eingabe, fehler: falsch } = reklamationseingabe(form, mitKosten)
    if (geaendert && aenderbar && Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return false }
    setLaeuft(true)
    setMeldung(null)
    let gut = true
    try {
      let x = r
      if (geaendert && aenderbar) { x = await aendereReklamation(r, eingabe); uebernimm(x) }
      uebernimm(await was(x))
      setMeldung({ tone: 'positive', title: titel })
    } catch (e) {
      gut = false
      const felder = e instanceof ApiError ? e.fields : {}
      if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFehler(felder))
      setMeldung(ungewiss(e) ? { tone: 'warning', title: 'Keine Antwort vom Server.', text: 'Vielleicht ist es gesichert. Bitte neu laden, dann steht hier der Stand.', neuLaden: true }
        : { tone: 'negative', title: ablehnen, text: Object.values(felder).join(' ') || fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    }
    setLaeuft(false)
    return gut
  }
  const sichern = () => { if (geaendert && aenderbar) void tue((x) => Promise.resolve(x), 'Gesichert.', 'Nicht gesichert.') }
  const ausgeben = async () => {
    if (!r || laeuft) return
    // Das Fenster muss im Klick aufgehen; den Bericht bekommt es, sobald er abgelegt ist.
    const fenster = window.open('', '_blank')
    let adresse = ''
    const gut = await tue(async (x) => { const neu = await gibBerichtAus(x); if (neu.dokument && neu.dokumentversion) adresse = inhaltUrl(neu.dokument, neu.dokumentversion, true); return neu }, '8D-Bericht ist abgelegt.', 'Bericht nicht ausgegeben.')
    if (gut && adresse && fenster) fenster.location.href = adresse
    else fenster?.close()
    if (gut && adresse && !fenster) setMeldung({ tone: 'positive', title: '8D-Bericht ist abgelegt.', bericht: adresse })
  }
  /** Was noch fehlt, rechnet der Server aus dem Gesicherten: also erst sichern, dann fragen. */
  const frageAbschluss = async () => { if (!geaendert || (await tue((x) => Promise.resolve(x), 'Gesichert.', 'Nicht gesichert.'))) setAbschluss(true) }
  const oeffnen = async () => {
    if (await bestaetige({ titel: `${nummer} wieder öffnen?`, text: 'Dann lässt sie sich wieder bearbeiten. Ausgegebene Berichte bleiben, wie sie sind.', aktion: 'Wieder öffnen', ton: 'normal' })) await tue(oeffneWieder, 'Die Reklamation ist wieder offen.', 'Nicht geöffnet.')
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && aenderbar) { e.preventDefault(); sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getReklamationsaenderungen(nummer, signal), [nummer])
  const setze = (teil: Partial<Reklamationsform>) => { setForm((f) => ({ ...f, ...teil })); setFehler({}) }
  const zeile = (name: 'auftrag' | 'fremdreferenz' | 'frist' | 'team', label: string, x: { max?: number; hint?: string; type?: string; wide?: boolean } = {}) => (
    <Field id={`qr-${name}`} label={label} error={fehler[name]} hint={x.hint} wide={x.wide}>
      <input id={`qr-${name}`} className="tw-input" type={x.type} maxLength={x.max} autoComplete="off" readOnly={!aenderbar} value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`qr-${name}`, fehler[name], x.hint)} />
    </Field>
  )
  const text = (name: 'ursache' | 'abschluss', label: string, hint: string) => (
    <Field id={`qr-${name}`} label={label} wide error={fehler[name]} hint={hint}>
      <textarea id={`qr-${name}`} className="tw-input tw-qm-text" rows={3} maxLength={2000} readOnly={!aenderbar} value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`qr-${name}`, fehler[name], hint)} />
    </Field>
  )

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{`Reklamation ${nummer}`}</h1>
            {r ? <StatusBadge tone={REKLAMATIONSSTATUS[r.status].tone}>{REKLAMATIONSSTATUS[r.status].text}</StatusBadge> : null}
            {r?.berechtigt != null && r.status === 'Abgeschlossen' ? <StatusBadge tone="neutral">{r.berechtigt ? 'berechtigt' : 'nicht berechtigt'}</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">{r ? <>{[RICHTUNG[r.richtung], r.partnername].filter(Boolean).join(' · ')} · erfasst <span data-tag>{formatDate(r.eingang)}</span> von {r.erstelltVon}</> : ''}</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {aenderbar ? <button type="button" className={geaendert ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft || !geaendert} onClick={sichern}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {r && darf(BERICHT) && !nurAnzeigen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void ausgeben()}>8D-Bericht ausgeben</button> : null}
            {r && darf(BERICHT) ? <a className="tw-btn tw-btn-transparent" href={berichtUrl(r.nummer)} target="_blank" rel="noreferrer">Entwurf ansehen</a> : null}
            {aenderbar ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void frageAbschluss()}>Abschließen …</button> : null}
            {fuehren && r?.status === 'Abgeschlossen' ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void oeffnen()}>Wieder öffnen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {r ? <div className="tw-objhead-figures"><Figure label="Antwort bis" value={formatDate(r.frist)} emphasized />{r.kostenEuro == null ? null : <Figure label="Kosten" value={formatCurrency(r.kostenEuro)} />}</div> : null}
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStoss((n) => n + 1) }}>Neu laden</button> : meldung.bericht ? <a className="tw-btn" href={meldung.bericht} target="_blank" rel="noreferrer">Bericht öffnen</a> : undefined}>{meldung.text}</MessageStrip></div> : null}
      </header>
      {r ? (
        <div className="tw-objbody">
          <div className="tw-col-main">
            {r.ueberfaellig ? <MessageStrip tone="negative" title="Die Antwortfrist ist vorbei.">{aenderbar ? 'Bitte antworten oder eine neue Frist vereinbaren und eintragen.' : null}</MessageStrip> : null}
            <Card title="Worum es geht" id="card-qr-befunde">
              <div className="tw-tabelle-region">
                <table className="tw-table" aria-labelledby="card-qr-befunde">
                  <thead><tr><th scope="col">Befund</th><th scope="col">Was ist nicht in Ordnung</th><th scope="col">Teil</th><th scope="col" className="tw-end">Stück</th><th scope="col">Stand</th></tr></thead>
                  <tbody>
                    {r.befunde.map((b) => (
                      <tr key={b.nummer}>
                        <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'befund', nummer: b.nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>{b.nummer}</a></td>
                        <td className="tw-cell-wrap">{b.fehler}{b.beschreibung ? <span className="tw-caption tw-vo-unten">{b.beschreibung}</span> : null}</td>
                        <td className="tw-cell-wrap">{b.bezeichnung ?? '–'}<span className="tw-caption tw-vo-unten">{[mitIndex(b.artikel, b.index), b.charge ? `Charge ${b.charge}` : null, b.fertigungsauftrag ? `Auftrag ${b.fertigungsauftrag}` : null].filter(Boolean).join(' · ')}</span></td>
                        <td className="tw-end">{b.menge === null ? 'offen' : stueck(b.menge)}</td>
                        <td><StatusBadge tone={BEFUNDSTATUS[b.status].tone}>{BEFUNDSTATUS[b.status].text}</StatusBadge></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>
            <Massnahmenkarte r={r} nurAnzeigen={Boolean(nurAnzeigen)} laeuft={laeuft} tue={tue} onNeu={(x, titel) => { if (geaendert) setR(x); else uebernimm(x); setMeldung({ tone: 'positive', title: titel }) }} />
            <Card title="Ursache und Antwort" id="card-qr-antwort">
              <form className="tw-form" aria-label="Reklamation" noValidate onSubmit={(e) => { e.preventDefault(); sichern() }}>
                <div className="tw-form-grid">
                  {text('ursache', 'Ursache', 'Warum ist es passiert, und warum hat es niemand bemerkt?')}
                  {text('abschluss', 'Antwort zum Abschluss', r.richtung === 'Lieferant' ? 'Was der Lieferant zugesagt hat und wie es ausgeht' : 'Was die andere Seite bekommt, z. B. Ersatz bis wann')}
                  {zeile('team', 'Beteiligt', { max: 300, wide: true, hint: 'Steht im Bericht als Team' })}
                  {zeile('frist', 'Antwort bis', { type: 'date' })}
                  {mitPartner && r.richtung !== 'Intern' ? zeile('fremdreferenz', r.richtung === 'Kunde' ? 'Reklamationsnummer des Kunden' : 'Zeichen des Lieferanten', { max: 200 }) : null}
                  {mitPartner && r.richtung === 'Kunde' ? zeile('auftrag', 'Kundenauftrag', { max: 20 }) : null}
                  {mitKosten ? <Field id="qr-kosten" label="Kosten" number unit="€" error={fehler.kostenEuro} hint="Gutschrift, Ersatz, Fracht"><input id="qr-kosten" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={15} readOnly={!aenderbar} value={form.kosten} onChange={(e) => setze({ kosten: e.target.value })} {...fieldAria('qr-kosten', fehler.kostenEuro, 'hint')} /></Field> : null}
                </div>
                <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
              </form>
            </Card>
            {/* Bericht und Schriftwechsel nennen den Partner. */}
            {mitPartner ? <Dokumentekarte objekt={{ modul: 'qualitaet', objektart: 'Reklamation', schluessel: r.nummer }} titel="Fotos und Dokumente" nurLesen={Boolean(nurAnzeigen)} stand={`${r.nummer}-${r.berichtversion}`} /> : null}
            <Aenderungen laden={ladeAenderungen} stand={`${r.nummer}-${r.version}`} />
          </div>
          <div className="tw-col-side">
            {r.status === 'Offen' ? (
              <Card title="Bis zum Abschluss" id="card-qr-fehlt">
                {r.hindernisse.length === 0 ? <p>Alles da. Die Reklamation lässt sich abschließen.</p> : <ul className="tw-list-plain tw-qm-fehlt">{r.hindernisse.map((h) => <li key={h}>{h}</li>)}</ul>}
              </Card>
            ) : <Card title="Abgeschlossen" id="card-qr-fertig"><p>{`${r.abgeschlossenAm ? formatTag(r.abgeschlossenAm) : ''}${r.abgeschlossenVon ? ` von ${r.abgeschlossenVon}` : ''}`}</p></Card>}
            {mitPartner && r.dokument && r.dokumentversion ? <Card title="8D-Bericht" id="card-qr-bericht"><p><a className="tw-link" href={inhaltUrl(r.dokument, r.dokumentversion, true)} target="_blank" rel="noreferrer">{`Version ${r.berichtversion}`}</a>{r.berichtAm ? <span className="tw-caption tw-vo-unten" data-tag>{`ausgegeben ${formatTag(r.berichtAm)}`}</span> : null}</p></Card> : null}
            <Rueckfragenkarte objekt={{ modul: 'qualitaet', objektart: 'Reklamation', schluessel: r.nummer }} stand={`${r.status}-${r.version}`} />
          </div>
        </div>
      ) : null}
      {abschluss && r ? <Abschlussdialog hindernisse={r.hindernisse} offene={r.massnahmen.filter((m) => m.status === 'Offen').map((m) => `Maßnahme ${m.nr} ist noch offen.`)} vorgabe={form.abschluss} laeuft={laeuft} onAbbruch={() => setAbschluss(false)} onAbschluss={(berechtigt, antwort) => { setAbschluss(false); void tue((x) => schliesseAb(x, berechtigt, antwort), 'Die Reklamation ist abgeschlossen.', 'Nicht abgeschlossen.') }} /> : null}
    </div>
  )
}

/** Berechtigt oder nicht: Was noch fehlt, steht gleich da und nicht erst als Ablehnung. */
function Abschlussdialog({ hindernisse, offene, vorgabe, laeuft, onAbschluss, onAbbruch }: { hindernisse: readonly string[]; /** Gilt auch, wenn die Beanstandung nicht zutraf. */ offene: readonly string[]; vorgabe: string; laeuft: boolean; onAbschluss: (berechtigt: boolean, antwort: string) => void; onAbbruch: () => void }) {
  const [berechtigt, setBerechtigt] = useState(true)
  const [antwort, setAntwort] = useState(vorgabe)
  const fehlt = berechtigt ? hindernisse : offene
  return (
    <Dialog id="qr-abschluss" formular titel="Reklamation abschließen" onAbbruch={onAbbruch}>
      <form className="tw-form" aria-label="Abschluss" noValidate onSubmit={(e) => { e.preventDefault(); onAbschluss(berechtigt, antwort.trim()) }}>
        <fieldset className="tw-rm-toepfe"><legend>War sie berechtigt?</legend>
          {[true, false].map((w) => <label key={String(w)} className="tw-rm-topf"><input type="radio" name="qr-berechtigt" data-startfokus={w || undefined} checked={berechtigt === w} onChange={() => setBerechtigt(w)} />{w ? 'Ja' : 'Nein'}</label>)}
        </fieldset>
        <Field id="qr-antwort" label={berechtigt ? 'Antwort' : 'Warum nicht?'} required wide><textarea id="qr-antwort" className="tw-input tw-qm-text" rows={3} maxLength={2000} aria-required="true" value={antwort} onChange={(e) => setAntwort(e.target.value)} /></Field>
        {fehlt.length > 0 ? <MessageStrip tone="warning" title="Es fehlt noch etwas."><ul className="tw-list-plain">{fehlt.map((h) => <li key={h}>{h}</li>)}</ul></MessageStrip> : null}
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft || fehlt.length > 0 || !antwort.trim()}>Abschließen</button></div>
      </form>
    </Dialog>
  )
}
