import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
import { Kundenname } from '../components/partner/Kundenname'
import { Partnermarke } from '../components/partner/Partnermarke'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, getArbeitsplaetze, type Arbeitsplatz, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import {
  FRIST_TEXT,
  betriebsmittelformularAus,
  betriebsmittelformularAusVorlage,
  betriebsmittelformularZuEingabe,
  createBetriebsmittel,
  deleteBetriebsmittel,
  euroText,
  findBetriebsmittel,
  getBetriebsmittelAenderungen,
  getBetriebsmittelstamm,
  getBetriebsmittelvorschlag,
  leeresBetriebsmittelformular,
  updateBetriebsmittel,
  type Betriebsmittel,
  type BetriebsmittelFeldfehler,
  type BetriebsmittelFormular,
  type Betriebsmittelstamm,
} from '../lib/betriebsmittel'
import { formatDate, formatTag } from '../lib/datum'
import { mengeText } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { Fristbadge, Statusbadge } from './BetriebsmittellistePage'

const PLATZSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Gruppe', gedaempft: true }]
interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }

/**
 * Betriebsmittel anlegen (CF01), ändern (CF02) oder anzeigen (CF03). Kundeneigentum mit Kunde und Kennzeichnung des
 * Kunden; Prüf-/Wartungsfrist als Datum. Strg+S sichert, F3 führt zur Liste.
 */
export function BetriebsmittelPage({ nummer, vorlage, nurAnzeigen, onOpen }: { nummer: string | null; vorlage?: string; nurAnzeigen?: boolean; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const nurLesen = Boolean(nurAnzeigen) || !darf(neu ? 'ressourcen.betriebsmittel.anlegen' : 'ressourcen.betriebsmittel.aendern')
  const saetze = darf('ressourcen.saetze.sehen')
  const [stamm, setStamm] = useState<Betriebsmittelstamm | null>(null)
  const [plaetze, setPlaetze] = useState<Arbeitsplatz[]>([])
  const [b, setB] = useState<Betriebsmittel | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<BetriebsmittelFormular>(leeresBetriebsmittelformular)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [vorschlag, setVorschlag] = useState<string | null>(null)
  const [feldfehler, setFeldfehler] = useState<BetriebsmittelFeldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [sichert, setSichert] = useState(false)
  const [nichtGefunden, setNichtGefunden] = useState(false)
  const [geladen, setGeladen] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  const [adresse, setAdresse] = useState({ nummer, vorlage })
  if (adresse.nummer !== nummer || adresse.vorlage !== vorlage) {
    setAdresse({ nummer, vorlage })
    setNichtGefunden(false)
    if (nummer === null && vorlage === undefined) {
      setB(null)
      setGeladen(null)
      laden(leeresBetriebsmittelformular())
      setLaedt(false)
    } else if (nummer === null || nummer !== geladen) {
      setLaedt(true)
    }
  }

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: fehlertext(e) }) }
    getBetriebsmittelstamm(ctrl.signal).then(setStamm, fehlt)
    getArbeitsplaetze(ctrl.signal).then(setPlaetze, () => setPlaetze([]))
    return () => ctrl.abort()
  }, [])

  useEffect(() => {
    if (!neu || nurLesen) return
    const ctrl = new AbortController()
    getBetriebsmittelvorschlag(ctrl.signal).then((v) => setVorschlag(v.nummer), () => setVorschlag(null))
    return () => ctrl.abort()
  }, [neu, nurLesen, geladen])

  useEffect(() => {
    const ziel = nummer ?? vorlage
    if (ziel === undefined || (nummer !== null && nummer === geladen)) return
    const ctrl = new AbortController()
    findBetriebsmittel(ziel, ctrl.signal).then(
      (x) => {
        setLaedt(false)
        if (!x) {
          setNichtGefunden(true)
          setMeldung({ tone: 'negative', title: `Betriebsmittel ${ziel} gibt es nicht.`, text: 'Bitte die Nummer prüfen. Prüfmittel stehen jetzt für sich, mit derselben Nummer (PM05).' })
          return
        }
        if (nummer !== null) {
          setGeladen(x.nummer)
          setB(x)
          laden(betriebsmittelformularAus(x))
        } else {
          setB(null)
          laden(betriebsmittelformularAusVorlage(x))
          setMeldung({ tone: 'information', title: `Vorlage ${x.nummer}.`, text: 'Werte sind übernommen; Nummer, Kennzeichnung, Frist und Bemerkung sind leer.' })
        }
        setFeldfehler({})
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Betriebsmittel nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, vorlage, geladen, laden])

  const sichern = useCallback(async () => {
    if (sichert || nurLesen) return
    const { eingabe, fehler } = betriebsmittelformularZuEingabe(form, b?.version ?? 0)
    if (Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const x = b ? await updateBetriebsmittel(b.id, eingabe) : await createBetriebsmittel(eingabe)
      setGeladen(x.nummer)
      setB(x)
      laden(betriebsmittelformularAus(x))
      setFeldfehler({})
      setMeldung({
        tone: 'positive',
        title: `Betriebsmittel ${x.nummer} ${b ? 'gesichert' : 'angelegt'}.`,
        text: x.einsetzbar ? `${x.artText} · ${x.statusText}.` : `${x.artText} · ${x.statusText} · nicht einsetzbar.`,
      })
      if (!b) onOpen({ page: 'betriebsmittel', nummer: x.nummer }, true)
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Konflikt.', text: e.message, neuLaden: true })
      } else if (e instanceof ApiError && e.status === 400) {
        mitFehlerfokus(() => setFeldfehler(e.fields as BetriebsmittelFeldfehler))
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: e.message })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [b, form, laden, nurLesen, onOpen, sichert])

  const loeschen = async () => {
    if (!b || !(await bestaetige({ titel: `Betriebsmittel ${b.nummer} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteBetriebsmittel(b.id, b.version)
      freigeben()
      meldeNachWechsel(`Betriebsmittel ${b.nummer} gelöscht.`)
      onOpen({ page: 'betriebsmittelliste' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
  }

  const liste: Route = { page: 'betriebsmittelliste', nurAnzeigen: nurAnzeigen || undefined }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern()
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen(liste)
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setze = (feld: keyof BetriebsmittelFormular) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((f) => ({ ...f, [feld]: wert }))
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }
  const f = (feld: keyof BetriebsmittelFormular) => ({ id: `cf-${feld}`, error: feldfehler[feld] })
  const bId = b?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getBetriebsmittelAenderungen(bId ?? '', signal), [bId])
  const titel = neu ? 'Betriebsmittel anlegen' : b ? `${b.nummer} ${b.bezeichnung}` : `Betriebsmittel ${nummer}`
  const code = neu ? 'CF01' : nurLesen ? 'CF03' : 'CF02'
  const kunde = form.eigentum === 'Kunde'
  const platz = plaetze.find((p) => p.nummer === form.arbeitsplatz)

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {b ? <Statusbadge b={b} /> : neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
            {b?.eigentum === 'Kunde' ? <StatusBadge tone="information">Kundeneigentum</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {neu ? 'Betriebsmittel anlegen' : nurLesen ? 'Betriebsmittel anzeigen' : 'Betriebsmittel ändern'} <span className="tw-mono">{code}</span>
            {b ? ` · ${b.artText} · Version ${b.version} · geändert ${formatTag(b.geaendertAm)}` : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || nichtGefunden || laedt} onClick={() => void sichern()}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {b && nurAnzeigen && darf('ressourcen.betriebsmittel.aendern') ? <a className="tw-btn" href={hrefFor({ page: 'betriebsmittel', nummer: b.nummer })}>Ändern</a> : null}
            {b && darf('ressourcen.betriebsmittel.anlegen') ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'betriebsmittel-anlegen', vorlage: b.nummer })}>Als Vorlage kopieren</button> : null}
            {b && !nurAnzeigen && darf('ressourcen.betriebsmittel.loeschen') ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          <Figure label="Prüfung / Wartung" value={b?.faelligAm ? formatDate(b.faelligAm) : '–'} emphasized />
          <Figure label="Frist" value={b ? FRIST_TEXT[b.frist] : '–'} />
          {b?.standmengeWert ? <Figure label="Standmenge" value={mengeText(b.standmengeWert)} unit={b.standmengeAnzeige ?? undefined} /> : null}
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setLaedt(true); setGeladen(null) }}>Neu laden</button>
                : nichtGefunden && nummer && darf('pruefmittel.pruefmittel.sehen') ? <a className="tw-btn" href={hrefFor({ page: 'pruefmittel', nummer })}>In den Prüfmitteln nachsehen</a> : undefined}>
              {meldung.text}
            </MessageStrip>
          ) : null}
          {b && b.frist === 'Ueberfaellig' ? (
            <MessageStrip tone="warning" title={`Frist überschritten seit ${formatDate(b.faelligAm ?? '')}.`}>
              Wartung einplanen und das neue Datum eintragen.
            </MessageStrip>
          ) : null}
          {nurLesen && !nurAnzeigen ? <MessageStrip tone="information" title="Nur Anzeige.">Für Änderungen fehlt die Berechtigung.</MessageStrip> : null}

          <form className="tw-form" aria-label="Betriebsmittel" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen || laedt}>
              <Card title="Grunddaten" id="card-cf-grund">
                <div className="tw-form-grid">
                  <Field {...f('nummer')} label="Nummer" hint={neu ? `Leer = nächste Nummer${vorschlag ? ` (${vorschlag})` : ''}. Später nicht änderbar.` : 'Nicht änderbar.'}>
                    <input id="cf-nummer" className="tw-input tw-mono" value={form.nummer} readOnly={!neu} maxLength={20} autoComplete="off" placeholder={neu ? (vorschlag ?? '') : undefined} onChange={setze('nummer')} {...fieldAria('cf-nummer', feldfehler.nummer, 'hint')} />
                  </Field>
                  <Field {...f('bezeichnung')} label="Bezeichnung" required wide>
                    <input id="cf-bezeichnung" className="tw-input" value={form.bezeichnung} maxLength={120} autoComplete="off" aria-required="true" placeholder="z. B. Matrize V12 88°" onChange={setze('bezeichnung')} {...fieldAria('cf-bezeichnung', feldfehler.bezeichnung)} />
                  </Field>
                  <Field {...f('art')} label="Art" required>
                    <Auswahlliste id="cf-art" value={form.art} aria-required="true" onChange={setze('art')} eintraege={stamm?.arten ?? []} {...fieldAria('cf-art', feldfehler.art)} />
                  </Field>
                  <Field {...f('status')} label="Status" required hint="Gesperrt, in Wartung oder extern: nicht einsetzbar">
                    <Auswahlliste id="cf-status" value={form.status} aria-required="true" onChange={setze('status')} eintraege={stamm?.status ?? []} {...fieldAria('cf-status', feldfehler.status, 'hint')} />
                  </Field>
                  {form.art === 'Pressform' ? (
                    <>
                      <Field {...f('formatLaengeMm')} label="Format Länge" unit="mm" number required hint="Innenmaß der Form, vor dem Besäumen">
                        <input id="cf-formatLaengeMm" className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" aria-required="true" value={form.formatLaengeMm} onChange={setze('formatLaengeMm')} {...fieldAria('cf-formatLaengeMm', feldfehler.formatLaengeMm, 'hint')} />
                      </Field>
                      <Field {...f('formatBreiteMm')} label="Format Breite" unit="mm" number required hint="Innenmaß der Form">
                        <input id="cf-formatBreiteMm" className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" aria-required="true" value={form.formatBreiteMm} onChange={setze('formatBreiteMm')} {...fieldAria('cf-formatBreiteMm', feldfehler.formatBreiteMm, 'hint')} />
                      </Field>
                      <Field {...f('besaeumrandMm')} label="Besäumrand je Seite" unit="mm" number hint="Pressrand, der abgesägt wird; leer = Vorgabe aus OMB2, 0 = nicht besäumen">
                        <input id="cf-besaeumrandMm" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.besaeumrandMm} onChange={setze('besaeumrandMm')} {...fieldAria('cf-besaeumrandMm', feldfehler.besaeumrandMm, 'hint')} />
                      </Field>
                    </>
                  ) : null}
                </div>
              </Card>
              <Card title="Eigentum" id="card-cf-eigentum">
                <div className="tw-form-grid">
                  <Field {...f('eigentum')} label="Eigentümer" required hint={kunde ? 'Beistellung des Kunden: bleibt Eigentum des Kunden' : undefined}>
                    <Auswahlliste id="cf-eigentum" value={form.eigentum} aria-required="true" onChange={setze('eigentum')} eintraege={stamm?.eigentum ?? []} {...fieldAria('cf-eigentum', feldfehler.eigentum, 'hint')} />
                  </Field>
                  {kunde ? (
                    <>
                      <Field {...f('kunde')} label="Kunde" required hint="Name, vorgeschlagen aus dem Partnerstamm" extra={<Partnermarke nummer={form.partner} text={form.kunde} />}>
                        <Kundenname id="cf-kunde" value={form.kunde} maxLength={80} aria-required="true" onChange={(e, partner) => { setze('kunde')(e); setForm((x) => ({ ...x, partner: partner ?? '' })) }} {...fieldAria('cf-kunde', feldfehler.kunde, 'hint')} />
                      </Field>
                      <Field {...f('kundenkennzeichnung')} label="Kennzeichnung des Kunden" hint="Nummer des Kunden, z. B. auf dem Typschild">
                        <input id="cf-kundenkennzeichnung" className="tw-input tw-mono" value={form.kundenkennzeichnung} maxLength={40} autoComplete="off" onChange={setze('kundenkennzeichnung')} {...fieldAria('cf-kundenkennzeichnung', feldfehler.kundenkennzeichnung, 'hint')} />
                      </Field>
                    </>
                  ) : null}
                  {saetze ? (
                    <Field {...f('anschaffungswertEuro')} label="Anschaffungswert" unit="€" number hint={kunde ? 'Optional, z. B. Versicherungswert' : undefined}>
                      <input id="cf-anschaffungswertEuro" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.anschaffungswertEuro} onChange={setze('anschaffungswertEuro')} {...fieldAria('cf-anschaffungswertEuro', feldfehler.anschaffungswertEuro, kunde ? 'hint' : undefined)} />
                    </Field>
                  ) : null}
                </div>
              </Card>
              <Card title="Ort und Fristen" id="card-cf-ort">
                <div className="tw-form-grid">
                  <Field {...f('arbeitsplatz')} label="Arbeitsplatz" hint={platz ? platz.bezeichnung : form.art === 'Pressform' ? 'Presse, auf der die Form läuft; ohne sie zählt das Format nicht' : 'Optional: fest zugeordnet'}>
                    <Auswahlliste id="cf-arbeitsplatz" filter leer="Keiner" keineTreffer="Kein Arbeitsplatz gefunden." value={form.arbeitsplatz} onChange={setze('arbeitsplatz')}
                      spalten={PLATZSPALTEN} eintraege={plaetze.map((p) => ({ wert: p.nummer, text: `${p.nummer} · ${p.bezeichnung}`, zellen: [p.nummer, p.bezeichnung, p.gruppeBezeichnung] }))} {...fieldAria('cf-arbeitsplatz', feldfehler.arbeitsplatz, 'hint')} />
                  </Field>
                  <Field {...f('standort')} label="Lagerort" hint="z. B. Werkzeugschrank, Formenlager Regal 3">
                    <input id="cf-standort" className="tw-input" value={form.standort} maxLength={80} autoComplete="off" onChange={setze('standort')} {...fieldAria('cf-standort', feldfehler.standort, 'hint')} />
                  </Field>
                  <Field {...f('faelligAm')} label="Nächste Prüfung / Wartung" hint={`Bald fällig ab ${stamm?.vorlaufTage ?? 30} Tagen vorher`}>
                    <input id="cf-faelligAm" className="tw-input" type="date" value={form.faelligAm} onChange={setze('faelligAm')} {...fieldAria('cf-faelligAm', feldfehler.faelligAm, 'hint')} />
                  </Field>
                  <Field {...f('standmengeWert')} label="Standmenge" number hint="Lebensdauer, z. B. Schuss, Hübe oder Betriebsstunden">
                    <input id="cf-standmengeWert" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.standmengeWert} onChange={setze('standmengeWert')} {...fieldAria('cf-standmengeWert', feldfehler.standmengeWert, 'hint')} />
                  </Field>
                  <Field {...f('standmengeEinheit')} label="Einheit der Standmenge">
                    <Auswahlliste id="cf-standmengeEinheit" leer="–" value={form.standmengeEinheit} onChange={setze('standmengeEinheit')} eintraege={stamm?.standmengeneinheiten.map((e) => ({ wert: e.kennung, text: e.anzeige })) ?? []} {...fieldAria('cf-standmengeEinheit', feldfehler.standmengeEinheit)} />
                  </Field>
                  <Field {...f('bemerkung')} label="Bemerkung" wide>
                    <input id="cf-bemerkung" className="tw-input" value={form.bemerkung} maxLength={500} autoComplete="off" onChange={setze('bemerkung')} {...fieldAria('cf-bemerkung', feldfehler.bemerkung)} />
                  </Field>
                </div>
              </Card>
            </fieldset>
          </form>
          {b ? <Aenderungen laden={ladeAenderungen} stand={`${b.id}-${b.version}`} /> : null}
        </div>
        <div className="tw-col-side">
          {b ? (
            <Card title="Auf einen Blick" id="card-cf-blick">
              <table className="tw-table" aria-labelledby="card-cf-blick">
                <tbody>
                  <tr><th scope="row">Einsetzbar</th><td>{b.einsetzbar ? 'Ja' : 'Nein'}</td></tr>
                  <tr><th scope="row">Prüfung / Wartung</th><td><Fristbadge b={b} /></td></tr>
                  <tr><th scope="row">Eigentum</th><td className="tw-cell-wrap">{b.eigentum === 'Kunde' ? `Kunde ${b.kunde ?? ''}` : 'Eigen'}</td></tr>
                  <tr><th scope="row">Arbeitsplatz</th><td>{b.arbeitsplatz ? <a className="tw-link tw-mono" href={hrefFor({ page: 'arbeitsplatz', nummer: b.arbeitsplatz })}>{b.arbeitsplatz}</a> : '–'}</td></tr>
                  {saetze && b.anschaffungswertEuro !== undefined && b.anschaffungswertEuro !== null ? <tr><th scope="row">Anschaffungswert</th><td>{euroText(b.anschaffungswertEuro)}</td></tr> : null}
                </tbody>
              </table>
              <p className="tw-caption tw-card-note">Prüf- und Wartungspläne, Zählerstände und Einsatzplanung folgen mit Instandhaltung und Plantafel.</p>
            </Card>
          ) : null}
        </div>
      </div>
    </div>
  )
}
