import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { fokussiereFeld, mitFehlerfokus } from '../lib/fokus'
import { feldwert, formatNumber } from '../lib/format'
import {
  bereichstext, createPresszeit, deletePresszeit, getPressenauskunft, getPresszeitAenderungen, getPresszeiten, leerePressenfrage, leeresPresszeitformular, lueckentext, minuten,
  pressenfrageAus, presszeitformularAus, presszeitformularZuEingabe, presszeitname, rohdickentext, updatePresszeit, zeitfelder,
  type Pressenauskunft, type Pressenfrage, type Pressenurteil, type Presszeit, type Presszeiten, type Presszeitformular,
} from '../lib/pressen'
import { bestaetige } from '../lib/rueckfrage'
import { hrefFor } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string }
type Fehler = Record<string, string | undefined>

/**
 * Presszeiten (OP4P): oben die Auskunft „Welche Presse kann das?“, darunter die Pflegetabelle. Ansehen mit ressourcen.arbeitsplatz.sehen,
 * pflegen mit ressourcen.presszeit.aendern.
 */
export function PresszeitenPage() {
  const pflegen = useDarf()('ressourcen.presszeit.aendern')
  const [daten, setDaten] = useState<Presszeiten | null>(null)
  const [stand, setStand] = useState(0)
  const { form, setForm, laden, geaendert } = useFormular<Presszeitformular>(leeresPresszeitformular)
  useUngesichert(geaendert && pflegen)
  const [bearbeitet, setBearbeitet] = useState<Presszeit | null>(null)
  const [feldfehler, setFeldfehler] = useState<Fehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [sichert, setSichert] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getPresszeiten(ctrl.signal).then(setDaten, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Presszeiten nicht geladen.', text: fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [stand])

  const setze = (feld: keyof Presszeitformular) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((f) => ({ ...f, [feld]: wert }))
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }
  const beginne = (z: Presszeit | null) => {
    setBearbeitet(z)
    laden(z ? presszeitformularAus(z) : leeresPresszeitformular(form.werkstoff, form.presse))
    setFeldfehler({})
  }

  const bearbeiten = async (z: Presszeit) => {
    if (geaendert && !(await bestaetige({ titel: 'Eingaben verwerfen?', text: 'Im Formular stehen Angaben, die noch nicht gesichert sind.', aktion: 'Verwerfen' }))) return
    beginne(z)
    // Das Formular steht unter der Tabelle; ohne Sprung sähe man nach dem Klick keine Wirkung.
    fokussiereFeld('op4p-dickeVonMm')
  }

  const sichern = async () => {
    if (sichert || !pflegen) return
    const { eingabe, fehler } = presszeitformularZuEingabe(form, bearbeitet?.version ?? 0)
    if (Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      return
    }
    setSichert(true)
    try {
      const z = bearbeitet ? await updatePresszeit(bearbeitet.id, eingabe) : await createPresszeit(eingabe)
      setMeldung({ tone: 'positive', title: `${presszeitname(z)} gesichert.`, text: `Zyklus ${minuten(z.zyklusMin)}.` })
      setBearbeitet(null)
      laden(leeresPresszeitformular(z.werkstoff, z.presse ?? ''))
      setFeldfehler({})
      setStand((s) => s + 1)
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFeldfehler({ ...e.fields }))
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? 'Nicht gesichert: Konflikt.' : 'Nicht gesichert.', text: fehlertext(e) })
      if (e instanceof ApiError && e.status === 409) setStand((s) => s + 1)
    } finally {
      setSichert(false)
    }
  }

  const loeschen = async (z: Presszeit) => {
    if (!(await bestaetige({ titel: `${presszeitname(z)} löschen?`, text: 'Für diese Dicken gibt es dann keine Zeit mehr, außer eine andere Zeile gilt.', aktion: 'Löschen' }))) return
    try {
      await deletePresszeit(z.id, z.version)
      if (bearbeitet?.id === z.id) beginne(null)
      setMeldung({ tone: 'positive', title: `${presszeitname(z)} gelöscht.`, text: '' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
    setStand((s) => s + 1)
  }

  const f = (feld: keyof Presszeitformular) => ({ id: `op4p-${feld}`, error: feldfehler[feld] })
  const eingabefeld = (feld: keyof Presszeitformular, label: string, unit: string, hint?: string) => (
    <Field key={feld} {...f(feld)} label={label} unit={unit} number required hint={hint}>
      <input id={`op4p-${feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={8} aria-required="true" value={form[feld]} onChange={setze(feld)} {...fieldAria(`op4p-${feld}`, feldfehler[feld], hint)} />
    </Field>
  )
  const bId = bearbeitet?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getPresszeitAenderungen(bId ?? '', signal), [bId])
  const werkstoffe = (daten?.werkstoffe ?? []).map((w) => ({ wert: w.nummer, text: w.nummer, suche: w.bezeichnung }))
  // Ein inzwischen gesperrter Werkstoff fehlt in der Auswahl, an seiner Zeile bleibt er stehen.
  const pflegewerkstoffe = bearbeitet && !werkstoffe.some((w) => w.wert === bearbeitet.werkstoff) ? [...werkstoffe, { wert: bearbeitet.werkstoff, text: bearbeitet.werkstoff, suche: '' }] : werkstoffe

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Presszeiten</h1>
          <p className="tw-objhead-sub">
            Welche Presse kann das, und wie lange dauert es? Etagen und Dickenbereich stehen an der Presse (<a className="tw-link" href={hrefFor({ page: 'arbeitsplatz-einstieg' })}>CR02</a>) <span className="tw-mono">OP4P</span>
          </p>
        </div>
      </header>
      <div className="tw-objbody tw-objbody-full">
        <div className="tw-col-main">
          <Auskunft daten={daten} werkstoffe={werkstoffe} />
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          <Card title="Gepflegte Zeiten" id="card-op4p-liste">
            <div className="tw-tabelle-region">
              <table className="tw-table" aria-labelledby="card-op4p-liste">
                <thead>
                  <tr>
                    <th scope="col">Werkstoff</th>
                    <th scope="col">Rohdicke</th>
                    <th scope="col">Presse</th>
                    {zeitfelder.map((z) => <th key={z.feld} scope="col" className="tw-end">{z.label}</th>)}
                    <th scope="col" className="tw-end">Zyklus</th>
                    <th scope="col">Je Platte</th>
                    <th scope="col">Bemerkung</th>
                    {pflegen ? <th scope="col"><span className="tw-visually-hidden">Aktionen</span></th> : null}
                  </tr>
                </thead>
                <tbody>
                  {(daten?.zeilen ?? []).map((z) => (
                    <tr key={z.id}>
                      <td className="tw-mono">{z.werkstoff}</td>
                      <td>{bereichstext({ vonMm: z.dickeVonMm, bisMm: z.dickeBisMm })}</td>
                      <td>{z.presse ? <a className="tw-link tw-mono" href={hrefFor({ page: 'arbeitsplatz', nummer: z.presse })} title={z.presseBezeichnung ?? undefined}>{z.presse}</a> : 'alle'}</td>
                      {zeitfelder.map((x) => <td key={x.feld} className="tw-end">{minuten(z[x.feld])}</td>)}
                      <td className="tw-end"><strong>{minuten(z.zyklusMin)}</strong>{z.vorbereitungBestimmt ? <span className="tw-caption"> (Vorbereitung)</span> : null}</td>
                      <td>{z.jePlatte.length > 0 ? z.jePlatte.map((p) => <div key={p.presse}><span className="tw-mono">{p.presse}</span>: {p.minuten === null ? 'Etagen fehlen' : minuten(p.minuten)}</div>) : '–'}</td>
                      <td className="tw-cell-wrap">{z.bemerkung}</td>
                      {pflegen ? (
                        <td className="tw-end">
                          <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void bearbeiten(z)} aria-label={`${presszeitname(z)} ändern`}>Ändern</button>
                          <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void loeschen(z)} aria-label={`${presszeitname(z)} löschen`}>Löschen</button>
                        </td>
                      ) : null}
                    </tr>
                  ))}
                  {daten?.zeilen.length === 0 ? <tr><td colSpan={pflegen ? 12 : 11} className="tw-muted">Noch keine Zeiten gepflegt.</td></tr> : null}
                </tbody>
              </table>
            </div>
            <p className="tw-caption tw-card-note">
              Zyklus = Heizen + Halten + Kühlen + Entnahme. Die nächste Form wird in dieser Zeit vorbereitet; dauert das länger, zählt die Vorbereitung. Je Platte = Zyklus geteilt durch die Etagen der Presse.
              Eine Zeile für eine einzelne Presse geht vor der für alle.
            </p>
          </Card>
          {daten && daten.luecken.length > 0 ? (
            <MessageStrip tone="warning" title="Für diese Rohdicken fehlt eine Zeit.">
              <ul className="tw-vs-roh">{daten.luecken.map((l) => <li key={`${l.werkstoff}|${l.presse}`}>{lueckentext(l)}</li>)}</ul>
            </MessageStrip>
          ) : null}
          {pflegen ? (
            <Card title={bearbeitet ? `${presszeitname(bearbeitet)} ändern` : 'Neue Zeile'} id="card-op4p-form">
              <form className="tw-form" aria-label="Presszeit" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
                <div className="tw-form-grid tw-form-grid-4">
                  <Field {...f('werkstoff')} label="Werkstoff" required hint="gilt für alle Sorten und Farben">
                    <Auswahlliste id="op4p-werkstoff" filter value={form.werkstoff} aria-required="true" onChange={setze('werkstoff')} eintraege={pflegewerkstoffe} {...fieldAria('op4p-werkstoff', feldfehler.werkstoff, 'h')} />
                  </Field>
                  {eingabefeld('dickeVonMm', 'Rohdicke von', 'mm', 'beide Grenzen zählen mit')}
                  {eingabefeld('dickeBisMm', 'Rohdicke bis', 'mm')}
                  <Field {...f('presse')} label="Presse" hint={daten?.pressen.length === 0 ? 'Kein Arbeitsplatz mit Technologie Plattenpressen' : undefined}>
                    <Auswahlliste id="op4p-presse" leer="alle Pressen" value={form.presse} onChange={setze('presse')} eintraege={(daten?.pressen ?? []).map((p) => ({ wert: p.nummer, text: `${p.nummer} · ${p.bezeichnung}` }))} {...fieldAria('op4p-presse', feldfehler.presse, daten?.pressen.length === 0 ? 'h' : undefined)} />
                  </Field>
                  {zeitfelder.map((z) => eingabefeld(z.feld, z.label, 'min', 'hint' in z ? z.hint : undefined))}
                  <Field {...f('bemerkung')} label="Bemerkung" wide>
                    <input id="op4p-bemerkung" className="tw-input" value={form.bemerkung} maxLength={200} autoComplete="off" onChange={setze('bemerkung')} {...fieldAria('op4p-bemerkung', feldfehler.bemerkung)} />
                  </Field>
                </div>
                <div className="tw-form-row">
                  <button type="submit" className="tw-btn tw-btn-emphasized" disabled={sichert}>Sichern</button>
                  {bearbeitet ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => beginne(null)}>Abbrechen</button> : null}
                </div>
              </form>
            </Card>
          ) : null}
          {bearbeitet ? <Aenderungen laden={ladeAenderungen} stand={`${bearbeitet.id}-${bearbeitet.version}`} /> : null}
        </div>
      </div>
    </div>
  )
}

/** „Welche Presse kann das?“: Platte eingeben, jede Presse mit Zeit oder mit dem Grund, warum sie nicht geht. */
function Auskunft({ daten, werkstoffe }: { daten: Presszeiten | null; werkstoffe: { wert: string; text: string; suche: string }[] }) {
  const [form, setForm] = useState<Pressenfrage>(leerePressenfrage)
  const [fehler, setFehler] = useState<Fehler>({})
  const [antwort, setAntwort] = useState<{ frage: string; auskunft: Pressenauskunft } | null>(null)
  const [stoerung, setStoerung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const { frage, fehler: eigene } = pressenfrageAus(form)
  // Nach jeder Änderung verschwindet die alte Antwort: Sie gälte für eine andere Platte.
  const auskunft = antwort?.frage === frage ? antwort.auskunft : null

  const setze = (feld: 'werkstoff' | 'dicke' | 'laenge' | 'breite') => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((x) => ({ ...x, [feld]: wert }))
    setFehler((x) => ({ ...x, [feld]: undefined }))
  }
  const pruefen = async () => {
    if (laeuft) return
    setStoerung(null)
    if (Object.keys(eigene).length > 0) { mitFehlerfokus(() => setFehler(eigene)); return }
    setLaeuft(true)
    try {
      setAntwort({ frage, auskunft: await getPressenauskunft(frage) })
      setFehler({})
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler({ ...e.fields }))
      else setStoerung(fehlertext(e))
    } finally {
      setLaeuft(false)
    }
  }
  const zahl = (feld: 'dicke' | 'laenge' | 'breite', label: string, hint: string, required = false) => (
    <Field id={`pw-${feld}`} label={label} unit="mm" number required={required} error={fehler[feld]} hint={hint}>
      <input id={`pw-${feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={9} aria-required={required || undefined} value={form[feld]} onChange={setze(feld)} {...fieldAria(`pw-${feld}`, fehler[feld], hint)} />
    </Field>
  )

  return (
    <Card title="Welche Presse kann das?" id="card-pw">
      <form className="tw-form" aria-label="Welche Presse kann das?" noValidate onSubmit={(e) => { e.preventDefault(); void pruefen() }}>
        <div className="tw-form-grid tw-form-grid-4">
          <Field id="pw-werkstoff" label="Werkstoff" required error={fehler.werkstoff}>
            <Auswahlliste id="pw-werkstoff" filter value={form.werkstoff} aria-required="true" onChange={setze('werkstoff')} eintraege={werkstoffe} {...fieldAria('pw-werkstoff', fehler.werkstoff)} />
          </Field>
          {zahl('dicke', 'Fertigdicke', 'so dick wird die Platte geliefert', true)}
          {zahl('laenge', 'Länge', 'vor dem Besäumen; leer = jedes Format')}
          {zahl('breite', 'Breite', 'Drehen ist erlaubt')}
        </div>
        <label className="tw-check"><input type="checkbox" checked={form.gehobelt} onChange={(e) => { const angehakt = e.target.checked; setForm((x) => ({ ...x, gehobelt: angehakt })) }} />Gehobelt{daten ? ` (${feldwert(daten.hobelzugabeMm)} mm Zugabe insgesamt)` : ''}</label>
        <div className="tw-form-row"><button type="submit" className="tw-btn" disabled={laeuft}>Pressen prüfen</button></div>
      </form>
      <div aria-live="polite">
        {stoerung ? <MessageStrip tone="negative" title="Nicht geprüft.">{stoerung}</MessageStrip> : null}
        {auskunft ? <Urteile auskunft={auskunft} /> : null}
      </div>
    </Card>
  )
}

function Urteile({ auskunft }: { auskunft: Pressenauskunft }) {
  return (
    <div className="tw-vs-plan">
      <p><strong>{rohdickentext(auskunft)}</strong></p>
      {auskunft.pressen.length === 0 ? <p className="tw-muted">Es gibt noch keine Presse. Einen Arbeitsplatz mit der Technologie Plattenpressen anlegen (CR01).</p> : (
        <div className="tw-tabelle-region">
          <table className="tw-table">
            <caption className="tw-visually-hidden">Ergebnis je Presse</caption>
            <thead><tr><th scope="col">Presse</th><th scope="col">Ergebnis</th><th scope="col">Pressform oder Grund</th><th scope="col" className="tw-end">Zyklus</th><th scope="col" className="tw-end">Etagen</th><th scope="col" className="tw-end">Je Platte</th></tr></thead>
            <tbody>
              {auskunft.pressen.map((u) => (
                <tr key={u.presse}>
                  <th scope="row"><a className="tw-link" href={hrefFor({ page: 'arbeitsplatz', nummer: u.presse })}>{u.presse} {u.bezeichnung}</a></th>
                  <td>{u.geeignet ? <StatusBadge tone="positive">Geeignet</StatusBadge> : <StatusBadge tone="neutral">Geht nicht</StatusBadge>}</td>
                  <td className="tw-cell-wrap">{u.geeignet ? u.formen.map((x) => <div key={x.nummer}>{x.nummer} {x.bezeichnung}, {formatNumber(x.laengeMm, 0)} × {formatNumber(x.breiteMm, 0)} mm</div>) : u.gruende.map((g) => <div key={g}>{g}</div>)}</td>
                  <Zeitzellen u={u} />
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}

function Zeitzellen({ u }: { u: Pressenurteil }) {
  if (!u.geeignet) return <><td className="tw-end">–</td><td className="tw-end">–</td><td className="tw-end">–</td></>
  return (
    <>
      <td className="tw-end">{u.zyklusMin === null ? 'keine Zeit gepflegt' : minuten(u.zyklusMin)}{u.bemerkung ? <div className="tw-caption">{u.bemerkung}</div> : null}</td>
      <td className="tw-end">{u.etagen ?? 'fehlen'}</td>
      <td className="tw-end">{minuten(u.jePlatteMin)}</td>
    </>
  )
}
