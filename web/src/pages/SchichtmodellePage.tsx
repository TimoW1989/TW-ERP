import { useEffect, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import {
  createGruppe,
  createSchichtmodell,
  deleteGruppe,
  deleteSchichtmodell,
  getGruppen,
  getSchichtmodelle,
  getTechnologien,
  updateGruppe,
  updateSchichtmodell,
  ApiError,
  type Arbeitsplatzgruppe,
  type Schichtmodell,
  type Technologie,
} from '../lib/api'
import { describeSchichtmodell, formatHours, WOCHENTAGE } from '../lib/datum'
import { useDarf } from '../lib/berechtigungen'
import type { Route } from '../lib/router'
import { formularstand, useUngesichert } from '../lib/ungesichert'
import { baueSchichten, pruefeSchichtzeilen, stundenJeWoche, zeilenAusSchichten, type Schichtvorlage, type Schichtzeile } from '../lib/schicht'
import { technologieName } from '../lib/technologie'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }
interface Bearbeitung { id: string; version: number; name: string; zeilen: Schichtzeile[]; anzahl: number }
const betrifft = (n: number) => (n === 1 ? '1 Arbeitsplatz' : `${n} Arbeitsplätze`)
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))
const LEER: Schichtvorlage[] = [{ beginn: '06:00', ende: '14:00', pause: '30' }, { beginn: '', ende: '', pause: '' }, { beginn: '', ende: '', pause: '' }]

/** Arbeitsplatzgruppen und Schichtmodelle (OP4A): anlegen, Schichtmodelle ändern (mit Hinweis auf betroffene Arbeitsplätze), löschen. */
export function SchichtmodellePage({ onOpen }: { onOpen: (r: Route) => void }) {
  // Ohne stammdaten.aendern nur Anzeige: Bearbeiten, Löschen und Anlegen entfallen.
  const aendern = useDarf()('ressourcen.stammdaten.aendern')
  const [gruppen, setGruppen] = useState<Arbeitsplatzgruppe[] | null>(null)
  const [modelle, setModelle] = useState<Schichtmodell[] | null>(null)
  const [technologien, setTechnologien] = useState<Technologie[]>([])
  const [gTechnologie, setGTechnologie] = useState('')
  const [stand, setStand] = useState(0)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [arbeitet, setArbeitet] = useState(false)
  const [gNummer, setGNummer] = useState('')
  const [gBezeichnung, setGBezeichnung] = useState('')
  const [mName, setMName] = useState('')
  const [tage, setTage] = useState<number[]>([1, 2, 3, 4, 5])
  const [zeilen, setZeilen] = useState<Schichtvorlage[]>(LEER)
  const [feldfehler, setFeldfehler] = useState<Record<string, string>>({})
  const [bearbeitung, setBearbeitung] = useState<Bearbeitung | null>(null)
  /** Stand beim Öffnen der Bearbeitung. Ein neues Modell gilt mit Namen, eine neue Gruppe mit Nummer oder Bezeichnung als begonnen. */
  const [geoeffnet, setGeoeffnet] = useState('')
  useUngesichert((bearbeitung !== null && formularstand([bearbeitung.name, bearbeitung.zeilen]) !== geoeffnet) || [gNummer, gBezeichnung, mName].some((x) => x.trim() !== ''))
  const nameRef = useRef<HTMLInputElement>(null)

  useEffect(() => { if (bearbeitung) nameRef.current?.focus() }, [bearbeitung?.id]) // eslint-disable-line react-hooks/exhaustive-deps -- nur beim Öffnen

  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getGruppen(ctrl.signal), getSchichtmodelle(ctrl.signal), getTechnologien(ctrl.signal)]).then(([g, m, t]) => { setGruppen(g); setModelle(m); setTechnologien(t) }, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Nicht geladen.', text: text(e) })
    })
    return () => ctrl.abort()
  }, [stand])

  const ausfuehren = async (aktion: () => Promise<Meldung>, praefix = '') => {
    setArbeitet(true)
    try {
      setMeldung(await aktion())
      setFeldfehler({})
      setStand((s) => s + 1)
    } catch (e) {
      const felder = e instanceof Error && 'fields' in e ? (e.fields as Record<string, string>) : {}
      mitFehlerfokus(() => setFeldfehler(Object.fromEntries(Object.entries(felder).map(([k, v]) => [praefix + k, v]))))
      const konflikt = e instanceof ApiError && e.status === 409
      setMeldung({ tone: 'negative', title: konflikt ? 'Konflikt.' : 'Nicht gesichert.', text: text(e), neuLaden: konflikt && praefix === 'e-' })
    } finally {
      setArbeitet(false)
    }
  }

  const gruppeAnlegen = () => ausfuehren(async () => {
    const g = await createGruppe({ nummer: gNummer.trim(), bezeichnung: gBezeichnung.trim(), technologie: gTechnologie || null })
    setGTechnologie('')
    setGNummer('')
    setGBezeichnung('')
    return { tone: 'positive', title: `Gruppe ${g.nummer} angelegt.`, text: 'Sie steht bei den Arbeitsplätzen zur Auswahl.' }
  }, 'g-')

  const modellAnlegen = () => {
    const { schichten, fehler } = baueSchichten(tage, zeilen)
    if (fehler) {
      setFeldfehler({ 'm-schichten': fehler })
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehler })
      return
    }
    void ausfuehren(async () => {
      const m = await createSchichtmodell({ name: mName.trim(), schichten })
      setMName('')
      return { tone: 'positive', title: `Schichtmodell „${m.name}“ angelegt.`, text: `${formatHours(m.stundenJeWoche)} h je Woche und Platz bei 100 % Nutzungsgrad.` }
    }, 'm-')
  }

  const modellLoeschen = async (m: Schichtmodell) => {
    if (!(await bestaetige({ titel: `Schichtmodell „${m.name}“ löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    void ausfuehren(async () => { await deleteSchichtmodell(m.id, m.version); return { tone: 'positive', title: `Schichtmodell „${m.name}“ gelöscht.`, text: '' } })
  }
  const gruppentechnologie = (g: Arbeitsplatzgruppe, technologie: string) => void ausfuehren(async () => {
    const neu = await updateGruppe({ ...g, technologie: technologie || null })
    return { tone: 'positive', title: `Gruppe ${neu.nummer} gesichert.`, text: technologie ? 'Arbeitsplätze ohne eigene Technologie nehmen diese Vorgabe.' : 'Ohne Vorgabe braucht jeder Arbeitsplatz der Gruppe eine eigene Technologie.' }
  })
  const gruppeLoeschen = async (g: Arbeitsplatzgruppe) => {
    if (!(await bestaetige({ titel: `Gruppe ${g.nummer} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    void ausfuehren(async () => { await deleteGruppe(g.id, g.version); return { tone: 'positive', title: `Gruppe ${g.nummer} gelöscht.`, text: '' } })
  }

  const bearbeiten = (m: Schichtmodell) => {
    setFeldfehler({})
    setMeldung(null)
    const zeilen = zeilenAusSchichten(m.schichten)
    setGeoeffnet(formularstand([m.name, zeilen]))
    setBearbeitung({ id: m.id, version: m.version, name: m.name, zeilen, anzahl: m.anzahlArbeitsplaetze })
  }

  const aenderungSichern = () => {
    if (!bearbeitung) return
    const { schichten, fehler } = pruefeSchichtzeilen(bearbeitung.zeilen)
    if (fehler) {
      setFeldfehler({ 'e-schichten': fehler })
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehler })
      return
    }
    void ausfuehren(async () => {
      const m = await updateSchichtmodell(bearbeitung.id, { name: bearbeitung.name.trim(), schichten, version: bearbeitung.version })
      setBearbeitung(null)
      return {
        tone: 'positive',
        title: `Schichtmodell „${m.name}“ gesichert.`,
        text: `${formatHours(m.stundenJeWoche)} h je Woche und Platz.${m.anzahlArbeitsplaetze ? ` Die Kapazität von ${betrifft(m.anzahlArbeitsplaetze)} rechnet ab sofort damit.` : ''}`,
      }
    }, 'e-')
  }

  /** Nach einem Konflikt: aktuellen Stand laden und die Bearbeitung damit neu beginnen. */
  const neuLaden = async () => {
    const id = bearbeitung?.id
    const aktuell = (await getSchichtmodelle()).find((m) => m.id === id)
    setStand((s) => s + 1)
    if (aktuell) bearbeiten(aktuell)
    else setBearbeitung(null)
    setMeldung({ tone: 'information', title: 'Neu geladen.', text: aktuell ? `Aktueller Stand von „${aktuell.name}“ (Version ${aktuell.version}). Änderung erneut vornehmen.` : 'Das Schichtmodell gibt es nicht mehr.' })
  }

  const setzeBearbeitung = (i: number, feld: keyof Schichtzeile, wert: string) =>
    setBearbeitung((b) => b && { ...b, zeilen: b.zeilen.map((z, j) => (j === i ? { ...z, [feld]: feld === 'wochentag' ? Number(wert) : wert } : z)) })

  const vorschau = bearbeitung ? pruefeSchichtzeilen(bearbeitung.zeilen) : null

  const setzeZeile = (i: number, feld: keyof Schichtvorlage, wert: string) =>
    setZeilen((zs) => zs.map((z, j) => (j === i ? { ...z, [feld]: wert } : z)))

  const technologiewahl = technologien.map((t) => ({ wert: t.kennung, text: t.bezeichnung }))

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Gruppen und Schichtmodelle</h1>
          <p className="tw-objhead-sub">Grundlagen für Arbeitsplätze: wozu sie gehören und wann sie arbeiten</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'arbeitsplaetze' })}>Zu den Arbeitsplätzen</button>
          </div>
        </div>
      </header>
      <div className="tw-objbody tw-objbody-even">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip
              tone={meldung.tone}
              title={meldung.title}
              onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => void neuLaden()}>Neu laden</button> : undefined}
            >
              {meldung.text}
            </MessageStrip>
          ) : null}
          <Card title="Schichtmodelle" id="card-modelle">
            <table className="tw-table" aria-labelledby="card-modelle">
              <thead>
                <tr>
                  <th scope="col">Name</th>
                  <th scope="col">Schichten</th>
                  <th scope="col" className="tw-end">h/Woche</th>
                  <th scope="col" className="tw-end">Arbeitsplätze</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {modelle?.map((m) => (
                  <tr key={m.id} className={bearbeitung?.id === m.id ? 'tw-row-selected' : undefined}>
                    <td>{m.name}</td>
                    <td className="tw-cell-wrap">{describeSchichtmodell(m).split(' · ').slice(0, 2).join(' · ')} · {[...new Set(m.schichten.map((s) => `${s.beginn}–${s.ende}`))].join(', ')}</td>
                    <td className="tw-end">{formatHours(m.stundenJeWoche)}</td>
                    <td className="tw-end">{m.anzahlArbeitsplaetze}</td>
                    <td className="tw-end" hidden={!aendern}>
                      <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} aria-label={`Schichtmodell ${m.name} bearbeiten`} onClick={() => bearbeiten(m)}>Bearbeiten</button>
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`Schichtmodell ${m.name} löschen`} onClick={() => void modellLoeschen(m)}>Löschen</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
          {bearbeitung ? (
          <Card title={`Schichtmodell ändern: ${modelle?.find((m) => m.id === bearbeitung.id)?.name ?? bearbeitung.name}`} id="card-modell-aendern">
            <form className="tw-form-grid tw-form-grid-1" onSubmit={(e) => { e.preventDefault(); aenderungSichern() }}>
              <MessageStrip tone={bearbeitung.anzahl ? 'warning' : 'information'}>
                {bearbeitung.anzahl
                  ? `Betrifft ${betrifft(bearbeitung.anzahl)}: deren Kapazität (Arbeitsplatz, Kapazitätsübersicht) rechnet nach dem Sichern sofort mit den neuen Schichten.`
                  : 'Noch kein Arbeitsplatz nutzt dieses Schichtmodell.'}
              </MessageStrip>
              <Field id="e-name" label="Name" required error={feldfehler['e-name']}>
                <input id="e-name" ref={nameRef} className="tw-input" value={bearbeitung.name} maxLength={100} aria-required="true" onChange={(e) => setBearbeitung({ ...bearbeitung, name: e.target.value })} {...fieldAria('e-name', feldfehler['e-name'])} />
              </Field>
              <table className="tw-table tw-table-form">
                <caption className="tw-label tw-caption-start">Schichten einzeln (über Mitternacht zählt zum Beginntag; leere Zeilen entfallen)</caption>
                <thead>
                  <tr>
                    <th scope="col">Tag</th>
                    <th scope="col">Beginn</th>
                    <th scope="col">Ende</th>
                    <th scope="col" className="tw-end">Pause min</th>
                    <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                  </tr>
                </thead>
                <tbody>
                  {bearbeitung.zeilen.map((z, i) => (
                    <tr key={i}>
                      <td>
                        <Auswahlliste zelle aria-label={`Zeile ${i + 1} Tag`} value={String(z.wochentag)} onChange={(e) => setzeBearbeitung(i, 'wochentag', e.target.value)} eintraege={WOCHENTAGE.map((t, j) => ({ wert: String(j + 1), text: t }))} />
                      </td>
                      <td><input className="tw-input tw-input-cell" aria-label={`Zeile ${i + 1} Beginn`} placeholder="hh:mm" value={z.beginn} onChange={(e) => setzeBearbeitung(i, 'beginn', e.target.value)} /></td>
                      <td><input className="tw-input tw-input-cell" aria-label={`Zeile ${i + 1} Ende`} placeholder="hh:mm" value={z.ende} onChange={(e) => setzeBearbeitung(i, 'ende', e.target.value)} /></td>
                      <td><input className="tw-input tw-input-cell tw-input-end" aria-label={`Zeile ${i + 1} Pause in Minuten`} inputMode="numeric" value={z.pause} onChange={(e) => setzeBearbeitung(i, 'pause', e.target.value)} /></td>
                      <td className="tw-end">
                        <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Zeile ${i + 1} entfernen`} onClick={() => setBearbeitung({ ...bearbeitung, zeilen: bearbeitung.zeilen.filter((_, j) => j !== i) })}>Entfernen</button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              {feldfehler['e-schichten'] ? <p className="tw-msg tw-msg-error" role="alert">{feldfehler['e-schichten']}</p> : null}
              <p className="tw-caption" aria-live="polite">
                {vorschau && !vorschau.fehler ? `${vorschau.schichten.length} Schichten · ${formatHours(stundenJeWoche(vorschau.schichten))} h je Woche und Platz bei 100 % Nutzungsgrad` : 'Zeilen prüfen.'}
              </p>
              <div className="tw-form-row">
                <button type="button" className="tw-btn" onClick={() => {
                  const letzte = bearbeitung.zeilen[bearbeitung.zeilen.length - 1]
                  setBearbeitung({ ...bearbeitung, zeilen: [...bearbeitung.zeilen, { wochentag: Math.min(7, (letzte?.wochentag ?? 0) + 1), beginn: letzte?.beginn ?? '', ende: letzte?.ende ?? '', pause: letzte?.pause ?? '' }] })
                }}>Schicht hinzufügen</button>
                <button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Sichern</button>
                <button type="button" className="tw-btn tw-btn-transparent" onClick={() => { setBearbeitung(null); setFeldfehler({}) }}>Abbrechen</button>
              </div>
            </form>
          </Card>
          ) : null}
          {aendern ? <Card title="Schichtmodell anlegen" id="card-modell-neu">
            <form className="tw-form-grid tw-form-grid-1" onSubmit={(e) => { e.preventDefault(); modellAnlegen() }}>
              <Field id="m-name" label="Name" required error={feldfehler['m-name']}>
                <input id="m-name" className="tw-input" value={mName} maxLength={100} placeholder="z. B. 3-Schicht Mo–Fr" aria-required="true" onChange={(e) => setMName(e.target.value)} {...fieldAria('m-name', feldfehler['m-name'])} />
              </Field>
              <fieldset className="tw-fieldset">
                <legend className="tw-label">Wochentage</legend>
                <div className="tw-checks">
                  {WOCHENTAGE.map((t, i) => (
                    <label key={t} className="tw-check">
                      <input type="checkbox" checked={tage.includes(i + 1)} onChange={(e) => setTage((ts) => (e.target.checked ? [...ts, i + 1] : ts.filter((x) => x !== i + 1)))} />
                      {t}
                    </label>
                  ))}
                </div>
              </fieldset>
              <table className="tw-table tw-table-form">
                <caption className="tw-label tw-caption-start">Schichten an jedem gewählten Tag (über Mitternacht: z. B. 22:00–06:00)</caption>
                <thead>
                  <tr>
                    <th scope="col">Schicht</th>
                    <th scope="col">Beginn</th>
                    <th scope="col">Ende</th>
                    <th scope="col" className="tw-end">Pause min</th>
                  </tr>
                </thead>
                <tbody>
                  {zeilen.map((z, i) => (
                    <tr key={i}>
                      <td>{i + 1}</td>
                      <td><input className="tw-input tw-input-cell" aria-label={`Schicht ${i + 1} Beginn`} placeholder="hh:mm" value={z.beginn} onChange={(e) => setzeZeile(i, 'beginn', e.target.value)} /></td>
                      <td><input className="tw-input tw-input-cell" aria-label={`Schicht ${i + 1} Ende`} placeholder="hh:mm" value={z.ende} onChange={(e) => setzeZeile(i, 'ende', e.target.value)} /></td>
                      <td><input className="tw-input tw-input-cell tw-input-end" aria-label={`Schicht ${i + 1} Pause in Minuten`} inputMode="numeric" value={z.pause} onChange={(e) => setzeZeile(i, 'pause', e.target.value)} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
              {feldfehler['m-schichten'] ? <p className="tw-msg tw-msg-error" role="alert">{feldfehler['m-schichten']}</p> : null}
              <div><button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Schichtmodell anlegen</button></div>
            </form>
          </Card> : null}
        </div>
        <div className="tw-col-side">
          <Card title="Arbeitsplatzgruppen" id="card-gruppen">
            <table className="tw-table" aria-labelledby="card-gruppen">
              <thead>
                <tr>
                  <th scope="col" className="tw-col-key">Gruppe</th>
                  <th scope="col">Bezeichnung</th>
                  <th scope="col">Technologie</th>
                  <th scope="col" className="tw-end">Arbeitsplätze</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {gruppen?.map((g) => (
                  <tr key={g.id}>
                    <td className="tw-mono">{g.nummer}</td>
                    <td>{g.bezeichnung}</td>
                    <td>
                      {aendern
                        ? <Auswahlliste zelle aria-label={`Technologie der Gruppe ${g.nummer}`} disabled={arbeitet} value={g.technologie ?? ''} leer="keine Vorgabe" eintraege={technologiewahl} onChange={(e) => { if (e.target.value !== (g.technologie ?? '')) gruppentechnologie(g, e.target.value) }} />
                        : g.technologie ? technologieName(g.technologie, technologien) : '–'}
                    </td>
                    <td className="tw-end">{g.anzahlArbeitsplaetze}</td>
                    <td className="tw-end" hidden={!aendern}>
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`Gruppe ${g.nummer} löschen`} onClick={() => void gruppeLoeschen(g)}>Löschen</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            <form className="tw-form-row tw-card-note" hidden={!aendern} onSubmit={(e) => { e.preventDefault(); void gruppeAnlegen() }}>
              <Field id="g-nummer" label="Gruppe" required error={feldfehler['g-nummer']}>
                <input id="g-nummer" className="tw-input tw-mono tw-input-short" value={gNummer} maxLength={20} aria-required="true" onChange={(e) => setGNummer(e.target.value)} {...fieldAria('g-nummer', feldfehler['g-nummer'])} />
              </Field>
              <Field id="g-bezeichnung" label="Bezeichnung" required error={feldfehler['g-bezeichnung']}>
                <input id="g-bezeichnung" className="tw-input" value={gBezeichnung} maxLength={200} aria-required="true" onChange={(e) => setGBezeichnung(e.target.value)} {...fieldAria('g-bezeichnung', feldfehler['g-bezeichnung'])} />
              </Field>
              <Field id="g-technologie" label="Technologie">
                <Auswahlliste id="g-technologie" value={gTechnologie} leer="keine Vorgabe" eintraege={technologiewahl} onChange={(e) => setGTechnologie(e.target.value)} />
              </Field>
              <button type="submit" className="tw-btn" disabled={arbeitet}>Gruppe anlegen</button>
            </form>
          </Card>
        </div>
      </div>
    </div>
  )
}
