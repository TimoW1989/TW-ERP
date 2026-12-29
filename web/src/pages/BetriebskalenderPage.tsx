import { useEffect, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import {
  ApiError,
  createKalenderzeitraum,
  deleteKalendertag,
  getBundeslaender,
  getFeiertagsvorschlag,
  getKalender,
  uebernehmeFeiertage,
  type Bundesland,
  type Feiertagsauswahl,
  type Feiertagsvorschlag,
  type Kalenderart,
  type Kalendertag,
  fehlertext,
} from '../lib/api'
import { formatDate, formatRange, parseIsoDate, WOCHENTAGE } from '../lib/datum'
import { ladeFeiertagsauswahl, speichereFeiertagsauswahl } from '../lib/feiertagsauswahl'
import { gruppiereKalender } from '../lib/kalender'
import { useDarf } from '../lib/berechtigungen'
import type { Route } from '../lib/router'
import { formularstand, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'

interface Meldung { tone: Tone; title: string; text: string }
const wochentag = (iso: string) => WOCHENTAGE[((parseIsoDate(iso)?.getDay() ?? 1) + 6) % 7]

/**
 * Betriebskalender (SCAL): Tage ohne Kapazität je Jahr – Feiertage (bundesweit oder je Bundesland, optional 24./31.12.)
 * als Vorschlag ansehen und übernehmen, Betriebsurlaub von–bis eintragen. Bundesland und 24./31.12. merkt der Browser.
 */
export function BetriebskalenderPage({ onOpen }: { onOpen: (r: Route) => void }) {
  // Ohne kalender.aendern nur Anzeige: Löschen, Feiertage übernehmen und Eintragen entfallen.
  const aendern = useDarf()('ressourcen.kalender.aendern')
  const [jahr, setJahr] = useState(() => new Date().getFullYear())
  const [tage, setTage] = useState<Kalendertag[] | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [stand, setStand] = useState(0)
  const [von, setVon] = useState('')
  const [bis, setBis] = useState('')
  const [bezeichnung, setBezeichnung] = useState('Betriebsurlaub')
  const [art, setArt] = useState<Kalenderart>('Betriebsurlaub')
  /** Zuletzt eingetragener (anfangs leerer) Zeitraum: ohne Abweichung davon keine Rückfrage beim Verlassen. */
  const zeitraum = formularstand([von, bis, bezeichnung, art])
  const [zeitraumStand, setZeitraumStand] = useState(zeitraum)
  useUngesichert(aendern && zeitraum !== zeitraumStand)
  const [feldfehler, setFeldfehler] = useState<Record<string, string>>({})
  const [arbeitet, setArbeitet] = useState(false)
  const [auswahl, setAuswahl] = useState<Feiertagsauswahl>(() => ladeFeiertagsauswahl(window.localStorage))
  const [laender, setLaender] = useState<Bundesland[]>([])
  const [vorschlag, setVorschlag] = useState<Feiertagsvorschlag[] | null>(null)

  useEffect(() => {
    const ctrl = new AbortController()
    getBundeslaender(ctrl.signal).then(setLaender, () => setLaender([]))
    return () => ctrl.abort()
  }, [])

  useEffect(() => {
    speichereFeiertagsauswahl(window.localStorage, auswahl)
    const ctrl = new AbortController()
    getFeiertagsvorschlag(jahr, auswahl, ctrl.signal).then(setVorschlag, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Vorschlag nicht geladen.', text: fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [jahr, auswahl])

  useEffect(() => {
    const ctrl = new AbortController()
    getKalender(jahr, ctrl.signal).then(setTage, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Kalender nicht geladen.', text: fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [jahr, stand])

  const zeitraeume = useMemo(() => gruppiereKalender(tage ?? []), [tage])
  const eingetragen = useMemo(() => new Set((tage ?? []).map((t) => t.datum)), [tage])
  const neu = (vorschlag ?? []).filter((v) => !eingetragen.has(v.datum)).length
  const landName = laender.find((l) => l.kuerzel === auswahl.bundesland)?.name

  const ausfuehren = async (aktion: () => Promise<Meldung>) => {
    setArbeitet(true)
    try {
      setMeldung(await aktion())
      setFeldfehler({})
      setStand((s) => s + 1)
    } catch (e) {
      if (e instanceof ApiError) mitFehlerfokus(() => setFeldfehler({ ...e.fields }))
      setMeldung({ tone: 'negative', title: 'Nicht ausgeführt.', text: fehlertext(e) })
    } finally {
      setArbeitet(false)
    }
  }

  const feiertage = () => ausfuehren(async () => {
    const r = await uebernehmeFeiertage(jahr, auswahl)
    return { tone: 'positive', title: `Feiertage ${jahr} übernommen${landName ? ` (${landName})` : ''}.`, text: `${r.angelegt.length} neu eingetragen, ${r.vorhanden} waren schon vorhanden.` }
  })

  const eintragen = () => ausfuehren(async () => {
    const r = await createKalenderzeitraum({ von, bis: bis || von, bezeichnung, art })
    setZeitraumStand(zeitraum)
    const erstes = r.angelegt[0]?.datum
    if (erstes && Number(erstes.slice(0, 4)) !== jahr) setJahr(Number(erstes.slice(0, 4)))
    return { tone: 'positive', title: `${bezeichnung} eingetragen.`, text: `${r.angelegt.length} Tage ohne Kapazität${r.vorhanden ? `, ${r.vorhanden} Tage hatten schon einen Eintrag` : ''}.` }
  })

  const loeschen = async (name: string, gruppe: Kalendertag[]) => (await bestaetige({ titel: `${name} löschen?`, text: `${gruppe.length === 1 ? 'Der Tag zählt' : `Die ${gruppe.length} Tage zählen`} danach wieder zur Kapazität.`, aktion: 'Löschen' })) && ausfuehren(async () => {
    for (const t of gruppe) await deleteKalendertag(t.id, t.version)
    return { tone: 'positive', title: `${name} gelöscht.`, text: `${gruppe.length === 1 ? '1 Tag hat' : `${gruppe.length} Tage haben`} wieder Kapazität laut Schichtmodell.` }
  })

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Betriebskalender {jahr}</h1>
          <p className="tw-objhead-sub">
            Feiertage und Betriebsurlaub: an diesen Tagen haben alle Arbeitsplätze keine Kapazität
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            <button type="button" className="tw-btn" title="Vorjahr" onClick={() => setJahr((j) => j - 1)}><span aria-hidden="true">‹ </span>{jahr - 1}</button>
            <button type="button" className="tw-btn" title="Folgejahr" onClick={() => setJahr((j) => j + 1)}>{jahr + 1}<span aria-hidden="true"> ›</span></button>
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'kapazitaet' })}>Kapazitätsübersicht</button>
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'arbeitsplaetze' })}>Zu den Arbeitsplätzen</button>
          </div>
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          <Card title={`Tage ohne Kapazität ${jahr}`} id="card-kalender">
            <table className="tw-table" aria-labelledby="card-kalender">
              <thead>
                <tr>
                  <th scope="col">Zeitraum</th>
                  <th scope="col">Tag</th>
                  <th scope="col" className="tw-end">Tage</th>
                  <th scope="col">Bezeichnung</th>
                  <th scope="col">Art</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {zeitraeume.map((z) => (
                  <tr key={z.von}>
                    <td>{formatRange(z.von, z.bis)}</td>
                    <td>{z.von === z.bis ? wochentag(z.von) : `${wochentag(z.von)}–${wochentag(z.bis)}`}</td>
                    <td className="tw-end">{z.tage.length}</td>
                    <td>{z.bezeichnung}</td>
                    <td><StatusBadge tone={z.art === 'Feiertag' ? 'neutral' : 'warning'}>{z.art}</StatusBadge></td>
                    <td className="tw-end">
                      {aendern ? (
                        <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`${z.bezeichnung} ${formatRange(z.von, z.bis)} löschen`} onClick={() => void loeschen(`${z.bezeichnung} ${formatRange(z.von, z.bis)}`, z.tage)}>
                          Löschen
                        </button>
                      ) : null}
                    </td>
                  </tr>
                ))}
                {tage && zeitraeume.length === 0 ? (
                  <tr><td colSpan={6} className="tw-muted">Für {jahr} ist nichts eingetragen. Rechts Bundesland wählen und die Feiertage übernehmen.</td></tr>
                ) : null}
              </tbody>
            </table>
          </Card>
        </div>
        <div className="tw-col-side">
          <Card title={`Feiertage ${jahr}`} id="card-feiertage">
            <div className="tw-form-grid tw-form-grid-1 tw-card-section">
              <Field id="kal-land" label="Bundesland" hint="Wird in diesem Browser gemerkt">
                <Auswahlliste id="kal-land" filter leer="Nur bundesweite Feiertage" keineTreffer="Kein Bundesland gefunden." value={auswahl.bundesland} onChange={(e) => { const wert = e.target.value; setAuswahl((a) => ({ ...a, bundesland: wert })) }} eintraege={laender.map((l) => ({ wert: l.kuerzel, text: l.name }))} {...fieldAria('kal-land', null, 'hint')} />
              </Field>
              <label className="tw-check">
                <input type="checkbox" checked={auswahl.heiligabendSilvester} onChange={(e) => { const angehakt = e.target.checked; setAuswahl((a) => ({ ...a, heiligabendSilvester: angehakt })) }} />
                24.12. und 31.12. ohne Kapazität (betriebsfrei)
              </label>
            </div>
            <table className="tw-table" aria-label={`Vorschlag Feiertage ${jahr}`}>
              <thead>
                <tr>
                  <th scope="col">Datum</th>
                  <th scope="col">Bezeichnung</th>
                  <th scope="col">Stand</th>
                </tr>
              </thead>
              <tbody>
                {vorschlag?.map((v) => (
                  <tr key={v.datum + v.bezeichnung}>
                    <td>{wochentag(v.datum)} {formatDate(v.datum)}</td>
                    <td className="tw-cell-wrap">{v.bezeichnung}{v.hinweis ? <span className="tw-calc-note">{v.hinweis}</span> : null}</td>
                    <td>{eingetragen.has(v.datum) ? <StatusBadge tone="positive">Eingetragen</StatusBadge> : <StatusBadge tone="information">Neu</StatusBadge>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            <div className="tw-card-note" hidden={!aendern}>
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={arbeitet || !vorschlag || neu === 0} onClick={() => void feiertage()}>
                {neu === 0 && vorschlag ? `Alle Feiertage ${jahr} sind eingetragen` : `${neu} ${neu === 1 ? 'Feiertag' : 'Feiertage'} ${jahr} übernehmen`}
              </button>
            </div>
          </Card>
          {aendern ? <Card title="Zeitraum eintragen" id="card-zeitraum">
            <form className="tw-form-grid tw-form-grid-1" onSubmit={(e) => { e.preventDefault(); void eintragen() }}>
              <Field id="kal-von" label="Von" required error={feldfehler.von}>
                <input id="kal-von" type="date" className="tw-input" value={von} aria-required="true" onChange={(e) => setVon(e.target.value)} {...fieldAria('kal-von', feldfehler.von)} />
              </Field>
              <Field id="kal-bis" label="Bis" error={feldfehler.bis} hint="Leer = nur ein Tag">
                <input id="kal-bis" type="date" className="tw-input" value={bis} min={von || undefined} onChange={(e) => setBis(e.target.value)} {...fieldAria('kal-bis', feldfehler.bis, 'hint')} />
              </Field>
              <Field id="kal-bezeichnung" label="Bezeichnung" required error={feldfehler.bezeichnung}>
                <input id="kal-bezeichnung" className="tw-input" value={bezeichnung} maxLength={100} aria-required="true" onChange={(e) => setBezeichnung(e.target.value)} {...fieldAria('kal-bezeichnung', feldfehler.bezeichnung)} />
              </Field>
              <Field id="kal-art" label="Art">
                <Auswahlliste id="kal-art" value={art} onChange={(e) => setArt(e.target.value as Kalenderart)} eintraege={[{ wert: 'Betriebsurlaub', text: 'Betriebsurlaub' }, { wert: 'Feiertag', text: 'Feiertag' }]} />
              </Field>
              <div>
                <button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Eintragen</button>
              </div>
            </form>
            <p className="tw-caption tw-card-note">Tage mit vorhandenem Eintrag (z. B. Feiertage) bleiben unverändert.</p>
          </Card> : null}
        </div>
      </div>
    </div>
  )
}
