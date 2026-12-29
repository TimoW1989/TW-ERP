import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { useStamm } from '../components/preise/Preiszeilen'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, isoDate } from '../lib/datum'
import { mitFehlerfokus } from '../lib/fokus'
import { feldwert, parseNumber, preiswert, zahlmeldung } from '../lib/format'
import { OBERFLAECHE } from '../lib/material'
import {
  ABLAUF_TEXT, BASISWAHL, BEZUG_TEXT, deleteRegel, getPreiseinstellung, getPreiseinstellungAenderungen, getRegelAenderungen, getRegeln, gruppentext, MINDERMENGE_TEXT, PREISBASIS, regelstand, regelwert, RUNDUNG_TEXT,
  sichereRegel, updatePreiseinstellung, ZUSCHLAG_TEXT, ZUSCHLAGSBEZUEGE,
  type Ablaufverhalten, type Feldfehler, type Mindermengenart, type Preisbasis, type Preiseinstellung, type Regelart, type Rundungsstufe, type Zuschlagsbezug, type Zuschlagsregel,
} from '../lib/preise'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'

interface Meldung { tone: Tone; title: string; text: string }
const wahl = <T extends string>(texte: Readonly<Record<T, string>>) => (Object.keys(texte) as T[]).map((wert) => ({ wert, text: texte[wert] }))
const ARTWAHL = (Object.keys(ZUSCHLAGSBEZUEGE) as Regelart[]).map((wert) => ({ wert, text: ZUSCHLAG_TEXT[wert] }))
const STANDTON = { gilt: 'positive', später: 'information', abgelaufen: 'neutral' } as const
const regelname = (r: Zuschlagsregel) => `${ZUSCHLAG_TEXT[r.art]} ${r.kunde ?? 'alle Kunden'}, ${gruppentext(r)}`

/** Preisregeln und Zuschläge (OVK1): Rundung, Ablauf und Mindermenge für den ganzen Betrieb, dazu Zuschläge je Preisgruppe und Kunde. */
export function PreisregelnPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const pflegen = darf('preise.regel.aendern')
  const [regeln, setRegeln] = useState<Zuschlagsregel[] | null>(null)
  const [stand, setStand] = useState(0)
  const [offen, setOffen] = useState<{ r: Zuschlagsregel | null } | null>(null)
  const [verlauf, setVerlauf] = useState<string | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const heute = isoDate(new Date())
  useEffect(() => {
    const ctrl = new AbortController()
    getRegeln(ctrl.signal).then(setRegeln, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Zuschläge nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [stand])
  const loesche = async (r: Zuschlagsregel) => {
    if (!(await bestaetige({ titel: `${ZUSCHLAG_TEXT[r.art]} löschen?`, text: `${r.kunde ? `Kunde ${r.kunde}` : 'Alle Kunden'}, ${gruppentext(r)}, ${regelwert(r)}. Für Preise und Belege vergangener Tage fehlt er dann auch; soll er nur enden, „Gültig bis“ setzen.`, aktion: 'Löschen' }))) return
    try {
      await deleteRegel(r)
      setVerlauf(null)
      setMeldung({ tone: 'positive', title: `${ZUSCHLAG_TEXT[r.art]} gelöscht.`, text: gruppentext(r) })
      setStand((s) => s + 1)
    } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) }) }
  }
  const ladeVerlauf = useCallback((signal: AbortSignal) => getRegelAenderungen(verlauf ?? '', signal), [verlauf])
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Preisregeln und Zuschläge</h1>
          <p className="tw-objhead-sub">Gelten für Preisauskunft und Belege <span className="tw-mono">OVK1</span></p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'preislisten' })}>Preislisten</button>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <Card title="Zuschläge" id="card-ovk-regeln" actions={pflegen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setOffen({ r: null })}>Zuschlag hinzufügen</button> : undefined}>
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-umbruch" aria-labelledby="card-ovk-regeln">
              <thead><tr><th scope="col">Zuschlag</th><th scope="col">Kunde</th><th scope="col">Material</th><th scope="col" className="tw-end">Wert</th><th scope="col">Gültig</th><th scope="col">Im Beleg</th><th scope="col">Bemerkung</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th></tr></thead>
              <tbody>
                {regeln?.map((r) => {
                  const s = regelstand(r, heute)
                  return (
                    <tr key={r.id}>
                      <td className="tw-cell-wrap">{ZUSCHLAG_TEXT[r.art]}</td>
                      <td className="tw-cell-wrap">{r.kunde ? `${r.kunde} ${r.kundenname ?? ''}` : 'alle'}</td>
                      <td className="tw-cell-wrap">{r.art === 'Energie' ? 'ganzer Beleg' : gruppentext(r)}</td>
                      <td className="tw-end tw-nowrap">{regelwert(r)}</td>
                      <td>{formatDate(r.gueltigAb)} – {r.gueltigBis ? formatDate(r.gueltigBis) : 'offen'}{s === 'gilt' ? null : <> <StatusBadge tone={STANDTON[s]}>{s}</StatusBadge></>}</td>
                      <td>{r.imBeleg ? 'eigene Zeile' : 'im Preis'}</td>
                      <td className="tw-cell-wrap">{r.bemerkung ?? '–'}</td>
                      <td className="tw-end tw-nowrap">
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Änderungen, ${regelname(r)}`} aria-pressed={verlauf === r.id} onClick={() => setVerlauf(verlauf === r.id ? null : r.id)}>Änderungen</button>
                        {pflegen ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Ändern, ${regelname(r)}`} onClick={() => setOffen({ r })}>Ändern</button> : null}
                        {pflegen ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Löschen, ${regelname(r)}`} onClick={() => void loesche(r)}>Löschen</button> : null}
                      </td>
                    </tr>
                  )
                })}
                {regeln?.length === 0 ? <tr><td colSpan={8} className="tw-muted">Keine Zuschläge.</td></tr> : null}
              </tbody>
            </table>
          </div>
        </Card>
        <p className="tw-caption">Eine Regel für einen Kunden geht der allgemeinen vor, die genauere Preisgruppe der weiteren; 0 nimmt aus. Ohne Regel sind Hobeln und Zuschneiden im Preis enthalten.</p>
        {verlauf ? <Aenderungen laden={ladeVerlauf} stand={`${verlauf}-${stand}`} /> : null}
        <Einstellungskarte pflegen={pflegen} mindestwert={darf('partner.konditionen.sehen')} />
      </div>
      {offen ? <Regeldialog r={offen.r} onAbbruch={() => setOffen(null)} onFertig={(r) => { setOffen(null); setMeldung({ tone: 'positive', title: `${ZUSCHLAG_TEXT[r.art]} gesichert.`, text: `${gruppentext(r)}: ${regelwert(r)}, ab ${formatDate(r.gueltigAb)}.` }); setStand((s) => s + 1) }} /> : null}
    </div>
  )
}

/** Einstellungen des Mandanten; ohne Recht nur zum Lesen. */
function Einstellungskarte({ pflegen, mindestwert }: { pflegen: boolean; mindestwert: boolean }) {
  const [alt, setAlt] = useState<Preiseinstellung | null>(null)
  const [e, setE] = useState<Preiseinstellung | null>(null)
  const [pauschale, setPauschale] = useState('')
  const [tage, setTage] = useState('')
  const [grenze, setGrenze] = useState('')
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [verlauf, setVerlauf] = useState(false)
  const uebernimm = (x: Preiseinstellung) => { setAlt(x); setE(x); setTage(String(x.vorwarnzeitTage)); setGrenze(feldwert(x.freigabeProzent)); setPauschale(x.mindermengenpauschale === null ? '' : preiswert(x.mindermengenpauschale)); setFehler({}) }
  useEffect(() => {
    const ctrl = new AbortController()
    getPreiseinstellung(ctrl.signal).then(uebernimm, (x: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(x) }) })
    return () => ctrl.abort()
  }, [])
  const mitPauschale = e?.mindermenge === 'Pauschale'
  const geaendert = JSON.stringify(e) !== JSON.stringify(alt) || (alt !== null && (tage !== String(alt.vorwarnzeitTage) || grenze !== feldwert(alt.freigabeProzent))) || (mitPauschale && pauschale !== (alt?.mindermengenpauschale === null || !alt ? '' : preiswert(alt.mindermengenpauschale)))
  const sichern = async () => {
    if (!e || laeuft) return
    const betrag = pauschale.trim() ? parseNumber(pauschale) : null
    if (mitPauschale && (betrag === null || Number.isNaN(betrag))) { mitFehlerfokus(() => setFehler({ mindermengenpauschale: zahlmeldung(pauschale, 'Bitte einen Betrag angeben.') })); return }
    const vorwarnzeitTage = parseNumber(tage)
    if (!Number.isInteger(vorwarnzeitTage)) { mitFehlerfokus(() => setFehler({ vorwarnzeitTage: 'Bitte ganze Tage angeben.' })); return }
    const freigabeProzent = parseNumber(grenze)
    if (Number.isNaN(freigabeProzent)) { mitFehlerfokus(() => setFehler({ freigabeProzent: zahlmeldung(grenze, 'Bitte eine Zahl angeben.') })); return }
    setLaeuft(true)
    try {
      uebernimm(await updatePreiseinstellung({ ...e, vorwarnzeitTage, freigabeProzent, mindermengenpauschale: mitPauschale ? betrag : null }))
      setMeldung({ tone: 'positive', title: 'Einstellungen gesichert.', text: 'Sie gelten ab der nächsten Preisfrage.' })
    } catch (x) {
      if (x instanceof ApiError && Object.keys(x.fields).length > 0) mitFehlerfokus(() => setFehler(x.fields))
      else setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: x instanceof ApiError && x.status === 409 ? `${fehlertext(x)} Bitte die Seite neu öffnen.` : fehlertext(x) })
    } finally { setLaeuft(false) }
  }
  const auswahl = <T extends string>(id: string, label: string, wert: T, texte: { wert: string; text: string }[], onWahl: (w: T) => void, hint?: string) => (
    <Field id={id} label={label} hint={hint}><Auswahlliste id={id} value={wert} onChange={(x) => onWahl(x.target.value as T)} eintraege={texte} {...fieldAria(id, null, hint)} /></Field>
  )
  const wo = mindestwert ? <>Den Betrag führt der Kunde; den Standard pflegt <a className="tw-link" href={hrefFor({ page: 'bedingungen' })}>Zahlungs- und Lieferbedingungen</a>.</> : 'Den Betrag führt der Kundenstamm.'
  return (
    <>
      <Card title="Einstellungen" id="card-ovk-einstellung" actions={<button type="button" className="tw-btn tw-btn-transparent" aria-label="Änderungen der Einstellungen" aria-pressed={verlauf} onClick={() => setVerlauf(!verlauf)}>Änderungen</button>}>
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {e && pflegen ? (
          <form className="tw-form" aria-label="Einstellungen" noValidate onSubmit={(x) => { x.preventDefault(); void sichern() }}>
            <div className="tw-form-grid">
              {auswahl<Rundungsstufe>('ovk-rundung', 'Preise runden auf', e.rundung, wahl(RUNDUNG_TEXT), (rundung) => setE({ ...e, rundung }), 'der Positionswert steht immer auf Cent')}
              {auswahl<Ablaufverhalten>('ovk-ablauf', 'Wenn das Preisblatt eines Kunden abgelaufen ist', e.abgelaufenesKundenblatt, wahl(ABLAUF_TEXT), (abgelaufenesKundenblatt) => setE({ ...e, abgelaufenesKundenblatt }), 'die Preisauskunft warnt in jedem Fall')}
              <Field id="ovk-vorwarnzeit" label="Aufgabe vor dem Ende eines Preisblatts" number unit="Tage" required error={fehler.vorwarnzeitTage} hint="an den Betreuer des Kunden, sonst an den Vertrieb">
                <input id="ovk-vorwarnzeit" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={3} aria-required value={tage} onChange={(x) => { setTage(x.target.value); setFehler({}) }} {...fieldAria('ovk-vorwarnzeit', fehler.vorwarnzeitTage, 'h')} />
              </Field>
              <Field id="ovk-grenze" label="Ohne zweite Person unter dem Standardpreis bis" number unit="%" required error={fehler.freigabeProzent} hint="für vereinbarte Preise und selbst bearbeitete Preislisten; 100 schaltet ab">
                <input id="ovk-grenze" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={6} aria-required value={grenze} onChange={(x) => { setGrenze(x.target.value); setFehler({}) }} {...fieldAria('ovk-grenze', fehler.freigabeProzent, 'h')} />
              </Field>
              {auswahl<Preisbasis>('ovk-basis', 'Neue Preisgruppen rechnen je', e.basisvorgabe, BASISWAHL, (basisvorgabe) => setE({ ...e, basisvorgabe }), 'Vorbelegung, je Zeile änderbar')}
              {auswahl<Mindermengenart>('ovk-mindermenge', 'Unter dem Mindestauftragswert', e.mindermenge, wahl(MINDERMENGE_TEXT), (mindermenge) => setE({ ...e, mindermenge }))}
              {mitPauschale ? (
                <Field id="ovk-pauschale" label="Pauschale" number unit="€" required error={fehler.mindermengenpauschale}>
                  <input id="ovk-pauschale" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={15} aria-required value={pauschale} onChange={(x) => { setPauschale(x.target.value); setFehler({}) }} {...fieldAria('ovk-pauschale', fehler.mindermengenpauschale)} />
                </Field>
              ) : null}
            </div>
            <p className="tw-caption">{wo}</p>
            <label className="tw-check"><input type="checkbox" checked={e.freigabeDurchAndere} onChange={(x) => setE({ ...e, freigabeDurchAndere: x.target.checked })} />Jede Preisliste muss jemand anderes freigeben als wer die Version bearbeitet hat</label>
            <div><button type="submit" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft}>Einstellungen sichern</button></div>
          </form>
        ) : e ? (
          <ul className="tw-vk-einstellungen">
            <li>Preise runden auf {RUNDUNG_TEXT[e.rundung]}</li>
            <li>Abgelaufenes Preisblatt eines Kunden: {ABLAUF_TEXT[e.abgelaufenesKundenblatt]}</li>
            <li>Aufgabe {e.vorwarnzeitTage} Tage vor dem Ende eines Preisblatts</li>
            <li>Mehr als {feldwert(e.freigabeProzent)} % unter dem Standardpreis gibt eine zweite Person frei</li>
            <li>Neue Preisgruppen rechnen je {PREISBASIS[e.basisvorgabe]}</li>
            <li>Unter dem Mindestauftragswert: {MINDERMENGE_TEXT[e.mindermenge]}{e.mindermengenpauschale === null ? '' : `, ${preiswert(e.mindermengenpauschale)} €`}. {wo}</li>
            {e.freigabeDurchAndere ? <li>Jede Preisliste muss jemand anderes freigeben als wer die Version bearbeitet hat</li> : null}
          </ul>
        ) : null}
      </Card>
      {verlauf ? <Aenderungen laden={getPreiseinstellungAenderungen} stand={`einstellung-${alt?.version ?? 0}`} /> : null}
    </>
  )
}

function Regeldialog({ r, onFertig, onAbbruch }: { r: Zuschlagsregel | null; onFertig: (r: Zuschlagsregel) => void; onAbbruch: () => void }) {
  const { werkstoffe, formen } = useStamm()
  const [f, setF] = useState({
    art: r?.art ?? ('Materialteuerung' as Regelart), bezug: r?.bezug ?? ('JeKg' as Zuschlagsbezug), wert: r ? feldwert(r.wert) : '', kunde: r?.kunde ?? '', werkstoff: r?.werkstoff ?? '', sorte: r?.sorte ?? '', form: r?.form ?? '', farbe: r?.farbe ?? '',
    oberflaeche: r?.oberflaeche ?? '', dickeVon: feldwert(r?.dickeVon ?? null), dickeBis: feldwert(r?.dickeBis ?? null), gueltigAb: r?.gueltigAb ?? isoDate(new Date()), gueltigBis: r?.gueltigBis ?? '', imBeleg: r?.imBeleg ?? true,
    belegtext: r?.belegtext ?? '', bemerkung: r?.bemerkung ?? '',
  })
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const jeGruppe = f.art !== 'Energie'
  const setze = (teil: Partial<typeof f>) => setF((x) => ({ ...x, ...teil }))
  const sorten = werkstoffe.find((w) => w.nummer === f.werkstoff)?.sorten.filter((s) => !s.gesperrt || s.bezeichnung === f.sorte) ?? []
  const farben = sorten.find((s) => s.bezeichnung === f.sorte)?.farben ?? []
  const sichern = async () => {
    if (laeuft) return
    const falsch: Record<string, string> = {}
    const zahl = (name: 'wert' | 'dickeVon' | 'dickeBis') => {
      const n = f[name].trim() ? parseNumber(f[name]) : null
      if (n !== null && Number.isNaN(n)) falsch[name] = zahlmeldung(f[name], 'Bitte eine Zahl angeben.')
      return n
    }
    const [wert, von, bis] = [zahl('wert'), zahl('dickeVon'), zahl('dickeBis')]
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    const t = (x: string) => x.trim() || null
    const g = (x: string) => (jeGruppe ? t(x) : null)
    setLaeuft(true)
    try {
      onFertig(await sichereRegel(r?.id ?? null, {
        art: f.art, bezug: f.bezug, wert, kunde: t(f.kunde), werkstoff: g(f.werkstoff), sorte: g(f.sorte), form: g(f.form), farbe: g(f.farbe), oberflaeche: g(f.oberflaeche), dickeVon: jeGruppe ? von : null, dickeBis: jeGruppe ? bis : null,
        gueltigAb: f.gueltigAb, gueltigBis: t(f.gueltigBis), imBeleg: f.art === 'Materialteuerung' ? f.imBeleg : true, belegtext: t(f.belegtext), bemerkung: t(f.bemerkung), version: r?.version ?? 0,
      }))
    } catch (e) {
      setLaeuft(false)
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      setMeldung(e instanceof ApiError && e.status === 409 ? `${fehlertext(e)} Bitte den Dialog neu öffnen.` : fehlertext(e))
    }
  }
  const eingabe = (name: 'wert' | 'dickeVon' | 'dickeBis' | 'gueltigAb' | 'gueltigBis' | 'belegtext' | 'bemerkung', label: string, mehr: { unit?: string; type?: string; required?: boolean; hint?: string; max?: number; wide?: boolean } = {}) => (
    <Field id={`ovk-${name}`} label={label} unit={mehr.unit} number={mehr.unit !== undefined} required={mehr.required} error={fehler[name]} hint={mehr.hint} wide={mehr.wide}>
      <input id={`ovk-${name}`} className={mehr.unit ? 'tw-input tw-input-end' : 'tw-input'} type={mehr.type} inputMode={mehr.unit ? 'decimal' : undefined} maxLength={mehr.max ?? 20} autoComplete="off" aria-required={mehr.required || undefined} value={f[name]}
        onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`ovk-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const liste = (name: 'sorte' | 'form' | 'farbe' | 'oberflaeche', label: string, leer: string, eintraege: { wert: string; text: string }[], teil: Partial<typeof f> = {}) => (
    <Field id={`ovk-${name}`} label={label} error={fehler[name]}>
      <Auswahlliste id={`ovk-${name}`} leer={leer} value={f[name]} disabled={!f.werkstoff} eintraege={eintraege} onChange={(e) => setze({ ...teil, [name]: e.target.value })} {...fieldAria(`ovk-${name}`, fehler[name])} />
    </Field>
  )
  return (
    <Dialog id="ovk-regel" formular titel={r ? 'Zuschlag ändern' : 'Zuschlag hinzufügen'} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          <Field id="ovk-art" label="Zuschlag" error={fehler.art}><Auswahlliste id="ovk-art" value={f.art} eintraege={ARTWAHL} onChange={(e) => { const art = e.target.value as Regelart; setze({ art, bezug: ZUSCHLAGSBEZUEGE[art].includes(f.bezug) ? f.bezug : (ZUSCHLAGSBEZUEGE[art][0] ?? 'JeKg') }) }} {...fieldAria('ovk-art', fehler.art)} /></Field>
          <Field id="ovk-bezug" label="Bezug" error={fehler.bezug}><Auswahlliste id="ovk-bezug" value={f.bezug} eintraege={ZUSCHLAGSBEZUEGE[f.art].map((b) => ({ wert: b, text: BEZUG_TEXT[b] }))} onChange={(e) => setze({ bezug: e.target.value as Zuschlagsbezug })} {...fieldAria('ovk-bezug', fehler.bezug)} /></Field>
          {eingabe('wert', 'Wert', { unit: BEZUG_TEXT[f.bezug], required: true, hint: '0 = kein Zuschlag' })}
          <Partnerwahl id="ovk-kunde" label="Kunde" rolle="Kunde" anlegen={false} value={f.kunde} onChange={(kunde) => setze({ kunde })} error={fehler.kunde} hint="leer = alle Kunden" />
          {jeGruppe ? (
            <>
              <Field id="ovk-werkstoff" label="Werkstoff" error={fehler.werkstoff} hint="leer = jedes Material"><Auswahlliste id="ovk-werkstoff" filter leer="jedes Material" eintraege={werkstoffe.filter((w) => !w.gesperrt || w.nummer === f.werkstoff).map((w) => ({ wert: w.nummer, text: w.nummer, suche: `${w.bezeichnung} ${w.kurzname ?? ''}` }))} value={f.werkstoff}
                onChange={(e) => setze(e.target.value ? { werkstoff: e.target.value, sorte: '', farbe: '' } : { werkstoff: '', sorte: '', form: '', farbe: '', oberflaeche: '', dickeVon: '', dickeBis: '' })} {...fieldAria('ovk-werkstoff', fehler.werkstoff, 'h')} /></Field>
              {liste('sorte', 'Sorte', 'alle Sorten', sorten.map((s) => ({ wert: s.bezeichnung, text: s.bezeichnung })), { farbe: '' })}
              {f.werkstoff ? (
                <>
                  {eingabe('dickeVon', 'Dicke von', { unit: 'mm' })}
                  {eingabe('dickeBis', 'Dicke bis', { unit: 'mm' })}
                  {liste('form', 'Form', 'alle Formen', formen.filter((x) => x.form !== 'Teil').map((x) => ({ wert: x.form, text: x.bezeichnung })))}
                  {liste('farbe', 'Farbe', 'alle Farben', [...new Set([...farben, ...(f.farbe ? [f.farbe] : [])])].map((x) => ({ wert: x, text: x })))}
                  {liste('oberflaeche', 'Oberfläche', 'alle Oberflächen', Object.entries(OBERFLAECHE).map(([wert, text]) => ({ wert, text })))}
                </>
              ) : null}
            </>
          ) : null}
          {eingabe('gueltigAb', 'Gültig ab', { type: 'date', required: true })}
          {eingabe('gueltigBis', 'Gültig bis', { type: 'date', hint: 'leer = unbefristet' })}
          {f.art !== 'Materialteuerung' || f.imBeleg ? eingabe('belegtext', 'Text im Beleg', { max: 80, hint: `leer = ${ZUSCHLAG_TEXT[f.art]}` }) : null}
          {eingabe('bemerkung', 'Bemerkung', { max: 200, wide: true })}
        </div>
        {f.art === 'Materialteuerung' ? <label className="tw-check"><input type="checkbox" checked={f.imBeleg} onChange={(e) => setze({ imBeleg: e.target.checked })} />Im Beleg als eigene Zeile ausweisen (sonst im Preis enthalten)</label> : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Sichern</button>
        </div>
      </form>
    </Dialog>
  )
}
