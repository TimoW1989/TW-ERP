import { useCallback, useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Bankdialog } from '../components/druck/Bankdialog'
import { ApiError, fehlertext, type Aenderung } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import {
  alsFirmenformular, deleteBank, DRUCKFELDER, getBankaenderungen, getBanken, getDruckstamm, getFirma, getFirmaAenderungen, getPruefliste, ibanLesbar, musterUrl, updateFirma,
  type Bankverbindung, type Druckstamm, type Firma, type Firmenfeld, type Komplfeld, type Pruefpunkt, type Pruefung,
} from '../lib/druck'
import { mitFehlerfokus } from '../lib/fokus'
import { protokollzeilen, wer, zeitpunkt } from '../lib/protokoll'
import { bestaetige } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string }
type Feldfehler = Readonly<Record<string, string | undefined>>
/** So lange steht eine geänderte Bankverbindung oben auf der Seite. */
const BANKHINWEIS_TAGE = 30
const gruppen: { titel: string; felder: { feld: Firmenfeld; label: string; max: number; hint?: string }[] }[] = [
  { titel: 'Anschrift und Kontakt', felder: [{ feld: 'strasse', label: 'Straße und Hausnummer', max: 100 }, { feld: 'plz', label: 'Postleitzahl', max: 5 }, { feld: 'ort', label: 'Ort', max: 60 }, { feld: 'telefon', label: 'Telefon', max: 40 }, { feld: 'eMail', label: 'E-Mail', max: 100 }, { feld: 'internet', label: 'Internet', max: 100 }] },
  { titel: 'Sitz und Register', felder: [{ feld: 'sitz', label: 'Sitz', max: 60 }, { feld: 'registergericht', label: 'Registergericht', max: 80 }, { feld: 'registernummer', label: 'Registernummer', max: 40 }, { feld: 'aufsichtsrat', label: 'Vorsitz des Aufsichtsrats', max: 100, hint: 'Vor- und Zuname; leer, wenn es keinen gibt' }] },
  { titel: 'Steuer', felder: [{ feld: 'ustIdNr', label: 'USt-IdNr.', max: 20, hint: 'Aufbau und Prüfziffer werden geprüft' }, { feld: 'steuernummer', label: 'Steuernummer', max: 20, hint: 'Steht nur ohne USt-IdNr. auf dem Beleg' }, { feld: 'wirtschaftsIdNr', label: 'Wirtschafts-IdNr.', max: 20, hint: 'Wahlweise' }] },
  { titel: 'Allgemeine Geschäftsbedingungen', felder: [{ feld: 'agb', label: 'Satz mit dem Verweis auf die AGB', max: 300 }, { feld: 'agbEn', label: 'Verweis auf die AGB, englisch', max: 300, hint: 'Leer: der deutsche' }] },
]
const KOMPL: { feld: Komplfeld; label: string; max: number }[] = [
  { feld: 'firma', label: 'Firma der Komplementärin', max: 100 }, { feld: 'sitz', label: 'Sitz der Komplementärin', max: 60 }, { feld: 'registergericht', label: 'Registergericht der Komplementärin', max: 80 },
  { feld: 'registernummer', label: 'Registernummer der Komplementärin', max: 40 }, { feld: 'aufsichtsrat', label: 'Vorsitz im Aufsichtsrat der Komplementärin', max: 100 },
]
const komplname = (f: Komplfeld) => `kompl${f.charAt(0).toUpperCase()}${f.slice(1)}`

/** Sprung aus der Prüfliste oder über `?feld=`. */
function springeZu(feld: string) {
  const ziel = document.getElementById(`fd-${feld}`)
  ziel?.scrollIntoView({ block: 'center' })
  ziel?.focus({ preventScroll: true })
}

/**
 * Firmendaten je Mandant (OX02): Pflichtangaben nach Rechtsform, Bankverbindungen und die Prüfliste je Belegart. Alles beginnt leer, das
 * Programm schlägt nichts vor. Unvollständig lässt sich sichern; einen endgültigen Beleg gibt es erst, wenn nichts mehr fehlt.
 */
export function FirmendatenPage() {
  const darfBank = useDarf()('druck.bankverbindung.aendern')
  const [firma, setFirma] = useState<Firma | null>(null)
  const [stamm, setStamm] = useState<Druckstamm | null>(null)
  const [banken, setBanken] = useState<Bankverbindung[] | null>(null)
  const [pruefung, setPruefung] = useState<Pruefung[] | null>(null)
  const [verlauf, setVerlauf] = useState<Aenderung[]>([])
  const [stand, setStand] = useState(0)
  const { form, setForm, laden, geaendert } = useFormular(() => alsFirmenformular(null))
  useUngesichert(geaendert)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [offen, setOffen] = useState<{ b: Bankverbindung | null } | null>(null)
  const naechste = useRef(1000)

  const zeige = useCallback((f: Firma) => { setFirma(f); laden(alsFirmenformular(f.daten)) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getDruckstamm(ctrl.signal), getFirma(ctrl.signal)]).then(
      ([s, f]) => { setStamm(s); zeige(f) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Firmendaten nicht geladen.', text: fehlertext(e) }) },
    )
    return () => ctrl.abort()
  }, [zeige])
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getBanken(ctrl.signal), getPruefliste(ctrl.signal), getBankaenderungen(ctrl.signal)]).then(
      ([b, p, a]) => { setBanken(b); setPruefung(p); setVerlauf(a) },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Bankverbindungen und Prüfliste nicht geladen.', text: fehlertext(e) }) },
    )
    return () => ctrl.abort()
  }, [stand])

  // Sprungziel aus einer Fehlermeldung: einmal, sobald die Felder da sind.
  const ziel = useRef(new URLSearchParams(window.location.hash.split('?')[1] ?? '').get('feld'))
  const bereit = firma !== null && banken !== null
  useEffect(() => {
    if (!bereit || !ziel.current) return
    springeZu(ziel.current)
    ziel.current = null
  }, [bereit])

  const regel = stamm?.rechtsformen.find((r) => r.wert === form.rechtsform)
  const pflicht = (feld: string) => regel?.pflichtfelder.includes(feld) ?? false
  const funktionen = (stamm?.funktionen ?? []).filter((f) => regel?.funktionen.includes(f.wert))

  const ausfuehren = async (titel: string, aktion: () => Promise<Meldung>) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      setMeldung(await aktion())
      setStand((s) => s + 1)
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? `${titel}: Konflikt.` : `${titel}.`, text: fehlertext(e) })
    } finally {
      setLaeuft(false)
    }
  }
  const sichern = () => {
    if (!firma || !regel) return
    void ausfuehren('Nicht gesichert', async () => {
      zeige(await updateFirma(form, regel, firma.version))
      setFehler({})
      return { tone: 'positive', title: 'Firmendaten gesichert.', text: 'Sie gelten für jeden Beleg ab jetzt; ausgegebene Belege bleiben, wie sie sind.' }
    })
  }
  const bankWeg = async (b: Bankverbindung) => {
    if (!(await bestaetige({ titel: `Bankverbindung ${b.bank} löschen?`, text: `IBAN ${ibanLesbar(b.iban)}, ${b.waehrung}. Neue Belege nennen sie dann nicht mehr; ausgegebene bleiben, wie sie sind.`, aktion: 'Löschen' }))) return
    void ausfuehren('Nicht gelöscht', async () => {
      await deleteBank(b)
      return { tone: 'positive', title: `Bankverbindung ${b.bank} gelöscht.`, text: ibanLesbar(b.iban) }
    })
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && !document.querySelector('dialog[open]')) { e.preventDefault(); sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const bankname = useCallback((id: string) => { const b = banken?.find((x) => x.id === id); return b ? `${b.bank} ${ibanLesbar(b.iban).slice(-7)}` : 'Gelöschte Bankverbindung' }, [banken])
  const ladeVerlauf = useCallback(async (signal: AbortSignal) => {
    const [f, b] = await Promise.all([getFirmaAenderungen(signal), getBankaenderungen(signal)])
    return [...f, ...b.map((a) => ({ ...a, teil: bankname(a.objektschluessel) }))].sort((x, y) => y.zeit.localeCompare(x.zeit))
  }, [bankname])
  // Nur, was die Zahlung umlenken kann, nicht Vorbelegung oder Reihenfolge.
  const bankhinweise = useMemo(() => {
    const seit = new Date()
    seit.setDate(seit.getDate() - BANKHINWEIS_TAGE)
    return verlauf.filter((a) => new Date(a.zeit) >= seit && a.aktion !== 'Angelegt')
      .map((a) => ({ a, felder: a.felder.filter((f) => ['Iban', 'Bic', 'Bank', 'Inhaber', 'Waehrung', 'Hinweis'].includes(f.feld)).flatMap((f) => protokollzeilen(f.feld === 'Iban' ? { ...f, alt: f.alt && ibanLesbar(f.alt), neu: f.neu && ibanLesbar(f.neu) } : f, DRUCKFELDER)) })).filter((x) => x.felder.length > 0)
  }, [verlauf])

  const setze = (feld: Firmenfeld | 'rechtsform', wert: string) => { setForm((f) => ({ ...f, [feld]: wert })); setFehler((f) => ({ ...f, [feld]: undefined })) }
  const setzeKompl = (feld: Komplfeld, wert: string) => { setForm((f) => ({ ...f, komplementaerin: { ...f.komplementaerin, [feld]: wert } })); setFehler((f) => ({ ...f, [komplname(feld)]: undefined })) }
  // Nach dem Entfernen passen die Nummern in den Meldungen nicht mehr zu den Zeilen.
  const setzePersonen = (vertretung: typeof form.vertretung) => { setForm((f) => ({ ...f, vertretung })); setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => !/^(komplV|v)ertretung/.test(k)))) }
  const textfeld = (id: string, label: string, wert: string, max: number, onWert: (w: string) => void, hint?: string) => (
    <Field key={id} id={`fd-${id}`} label={label} required={pflicht(id)} error={fehler[id]} hint={hint}>
      <input id={`fd-${id}`} className="tw-input" maxLength={max} autoComplete="off" value={wert} aria-required={pflicht(id) ? 'true' : undefined} onChange={(e) => onWert(e.target.value)} {...fieldAria(`fd-${id}`, fehler[id], hint)} />
    </Field>
  )
  const personenfeld = regel?.mitKomplementaerin ? 'komplVertretung' : 'vertretung'
  const personen = (
    <fieldset className="tw-fieldset">
      <legend className="tw-label">{regel?.mitKomplementaerin ? 'Geschäftsführung der Komplementärin' : 'Vertretung'}{pflicht(personenfeld) ? <span className="tw-required" aria-hidden="true"> *</span> : null}</legend>
      {form.vertretung.map((v, i) => {
        const nr = i + 1
        const aendere = (neu: Partial<typeof v>) => setzePersonen(form.vertretung.map((x) => (x.key === v.key ? { ...x, ...neu } : x)))
        const name = (teil: 'vorname' | 'nachname', label: string) => {
          const id = `vertretung${nr}${label}`
          return (
            <Field id={`fd-${id}`} label={`${label} ${nr}`} required error={fehler[id]}>
              <input id={`fd-${id}`} className="tw-input" maxLength={60} autoComplete="off" value={v[teil]} aria-required="true" onChange={(e) => aendere({ [teil]: e.target.value })} {...fieldAria(`fd-${id}`, fehler[id])} />
            </Field>
          )
        }
        return (
          <div key={v.key} className="tw-fd-person">
            {name('vorname', 'Vorname')}
            {name('nachname', 'Nachname')}
            <Field id={`fd-vertretung${nr}Funktion`} label={`Funktion ${nr}`} error={fehler[`vertretung${nr}Funktion`]}>
              <Auswahlliste id={`fd-vertretung${nr}Funktion`} value={regel?.funktionen.includes(v.funktion) ? v.funktion : regel?.funktionen[0] ?? v.funktion} onChange={(e) => aendere({ funktion: e.target.value })} eintraege={funktionen} />
            </Field>
            <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Person ${nr} entfernen`} onClick={() => setzePersonen(form.vertretung.filter((x) => x.key !== v.key))}>Entfernen</button>
          </div>
        )
      })}
      <div className="tw-form-row">
        <button type="button" id={`fd-${personenfeld}`} className="tw-btn" disabled={!regel} aria-describedby={fehler[personenfeld] ? 'fd-personen-msg' : undefined}
          onClick={() => setzePersonen([...form.vertretung, { key: naechste.current++, vorname: '', nachname: '', funktion: regel?.funktionen[0] ?? '', komplementaerin: regel?.mitKomplementaerin ?? false }])}>Person hinzufügen</button>
      </div>
      {fehler[personenfeld] ? <p id="fd-personen-msg" className="tw-msg tw-msg-error" role="alert">{fehler[personenfeld]}</p> : null}
    </fieldset>
  )

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Firmendaten</h1>
          <p className="tw-objhead-sub">Pflichtangaben und Bankverbindungen auf allen Belegen dieses Mandanten</p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn tw-btn-emphasized" disabled={!firma || !regel || laeuft} onClick={sichern}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {bankhinweise.map(({ a, felder }) => (
          <MessageStrip key={a.id} tone="warning" title={`Bankverbindung geändert: ${bankname(a.objektschluessel)}.`}>
            {`${felder.map((f) => (f.alt === null || f.alt === '' ? f.neu : `${f.feld} ${f.alt} → ${f.neu}`)).join('; ')}. ${zeitpunkt(a.zeit)}, ${wer(a)}. Nicht selbst veranlasst? Bitte sofort klären.`}
          </MessageStrip>
        ))}
        <MessageStrip tone="information" title="Fachkundig prüfen.">Die Prüfliste setzt gesetzliche Vorgaben technisch um und ersetzt keine Rechts- oder Steuerberatung. Bitte die Angaben vor dem ersten echten Beleg prüfen lassen.</MessageStrip>
        <div className="tw-bv-raster">
          <Card title="Angaben zur Firma" id="card-fd-firma">
            <div className="tw-fd-form tw-form">
              <div className="tw-form-grid">
                {textfeld('firma', 'Firma', form.firma, 100, (w) => setze('firma', w), 'Vollständig, mit der Rechtsform')}
                <Field id="fd-rechtsform" label="Rechtsform" required hint={regel?.hinweis}>
                  <Auswahlliste id="fd-rechtsform" value={form.rechtsform} disabled={!stamm} onChange={(e) => setze('rechtsform', e.target.value)} eintraege={stamm?.rechtsformen ?? []} />
                </Field>
              </div>
              {gruppen.map((g) => (
                <fieldset key={g.titel} className="tw-fieldset">
                  <legend className="tw-label">{g.titel}</legend>
                  <div className="tw-form-grid">{g.felder.map((f) => textfeld(f.feld, f.label, form[f.feld], f.max, (w) => setze(f.feld, w), f.hint))}</div>
                </fieldset>
              ))}
              {regel?.mitKomplementaerin ? (
                <fieldset className="tw-fieldset">
                  <legend className="tw-label">Komplementärin</legend>
                  <div className="tw-form-grid">{KOMPL.map((k) => textfeld(komplname(k.feld), k.label, form.komplementaerin[k.feld], k.max, (w) => setzeKompl(k.feld, w)))}</div>
                </fieldset>
              ) : null}
              {personen}
            </div>
          </Card>
          <Prueflistenkarte pruefung={pruefung} ungesichert={geaendert} />
        </div>
        <Card title="Bankverbindungen" id="card-fd-banken" actions={darfBank ? <button type="button" id="fd-bank" className="tw-btn tw-btn-transparent" onClick={() => setOffen({ b: null })}>Bankverbindung hinzufügen</button> : undefined}>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="card-fd-banken">
              <thead><tr><th scope="col">Bank</th><th scope="col">IBAN</th><th scope="col">BIC</th><th scope="col">Inhaber</th><th scope="col">Währung</th><th scope="col">Gültig</th><th scope="col">Vorbelegt für</th>{darfBank ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
              <tbody>
                {(banken ?? []).map((b) => (
                  <tr key={b.id}>
                    <td className="tw-cell-wrap">{b.bank}{b.standard ? <> <StatusBadge tone="information">Standard</StatusBadge></> : null}{b.immerNennen ? <> <StatusBadge tone="neutral">Immer im Seitenfuß</StatusBadge></> : null}</td>
                    <td className="tw-mono tw-nowrap">{ibanLesbar(b.iban)}</td>
                    <td className="tw-mono">{b.bic ?? '–'}</td>
                    <td className="tw-cell-wrap">{b.inhaber ?? 'Firma'}</td>
                    <td>{b.waehrung}</td>
                    <td className="tw-nowrap">{gueltig(b)}</td>
                    <td className="tw-cell-wrap">{b.belegarten.map((a) => stamm?.belegarten.find((x) => x.wert === a)?.text ?? a).join(', ') || '–'}</td>
                    {darfBank ? (
                      <td className="tw-end tw-nowrap">
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${bankname(b.id)} ändern`} onClick={() => setOffen({ b })}>Ändern</button>
                        <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${bankname(b.id)} löschen`} onClick={() => void bankWeg(b)}>Löschen</button>
                      </td>
                    ) : null}
                  </tr>
                ))}
                {banken?.length === 0 ? <tr><td colSpan={darfBank ? 8 : 7} className="tw-muted">Noch keine.</td></tr> : null}
              </tbody>
            </table>
          </div>
          <p className="tw-card-note tw-caption">Ein Beleg nennt die Bank, die an seinem Datum gilt und seine Währung hat: zuerst die für die Belegart vorbelegte, dann den Standard.{darfBank ? '' : ' Zum Ändern fehlt die Berechtigung „Eigene Bankverbindungen ändern“.'}</p>
        </Card>
        <Aenderungen laden={ladeVerlauf} stand={`${stand}`} namen={DRUCKFELDER} />
      </div>
      {offen && stamm ? (
        <Bankdialog b={offen.b} stamm={stamm} erste={banken?.length === 0} onAbbruch={() => setOffen(null)}
          onFertig={(b) => { setOffen(null); setMeldung({ tone: 'positive', title: `Bankverbindung ${b.bank} gesichert.`, text: ibanLesbar(b.iban) }); setStand((s) => s + 1) }} />
      ) : null}
    </div>
  )
}

const gueltig = (b: Bankverbindung) => (b.gueltigAb || b.gueltigBis ? `${b.gueltigAb ? `ab ${formatDate(b.gueltigAb)}` : ''}${b.gueltigAb && b.gueltigBis ? ' ' : ''}${b.gueltigBis ? `bis ${formatDate(b.gueltigBis)}` : ''}` : 'unbegrenzt')

/** Was je Belegart Pflicht ist, gegen den gesicherten Stand. */
function Prueflistenkarte({ pruefung, ungesichert }: { pruefung: Pruefung[] | null; ungesichert: boolean }) {
  const [art, setArt] = useState('Angebot')
  const gewaehlt = pruefung?.find((p) => p.belegart === art)
  const offen = (p: Pruefung) => p.punkte.filter((x) => x.stufe === 'Pflicht' && x.erfuellt === false).length
  const fehlt = gewaehlt ? offen(gewaehlt) : 0
  return (
    <Card title="Prüfliste" id="card-fd-pruefliste" actions={<a className="tw-btn tw-btn-transparent" href={musterUrl('De', 'Kurz', art)} target="_blank" rel="noopener noreferrer">Muster ansehen</a>}>
      <div className="tw-fd-seite">
        <Field id="fd-belegart" label="Belegart">
          <Auswahlliste id="fd-belegart" value={art} disabled={!pruefung} onChange={(e) => setArt(e.target.value)} eintraege={(pruefung ?? []).map((p) => ({ wert: p.belegart, text: offen(p) > 0 ? `${p.text} (${offen(p)} offen)` : p.text }))} />
        </Field>
        {gewaehlt ? (
          <>
            <p role="status">{fehlt > 0 ? `${fehlt} Pflichtangabe${fehlt === 1 ? ' fehlt' : 'n fehlen'}: Endgültige Belege werden abgelehnt, Entwurf und Muster gehen.` : 'Alle Pflichtangaben der Firma sind da.'}</p>
            {ungesichert ? <p className="tw-caption">Zeigt den gesicherten Stand, nicht die Eingaben links.</p> : null}
            <ul className="tw-fd-liste" aria-label={`Pflichtangaben ${gewaehlt.text}`}>
              {gewaehlt.punkte.map((p) => (
                <li key={`${p.bezeichnung}-${p.grundlage}`}>
                  <span>{p.bezeichnung}<br /><span className="tw-caption">{p.grundlage}</span></span>
                  <Punktstand p={p} />
                  {p.feld && p.erfuellt === false ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zum Feld: ${p.bezeichnung}`} onClick={() => springeZu(p.feld ?? '')}>Zum Feld</button> : null}
                </li>
              ))}
            </ul>
          </>
        ) : null}
      </div>
    </Card>
  )
}

function Punktstand({ p }: { p: Pruefpunkt }) {
  if (p.erfuellt === null) return <StatusBadge tone="neutral">Kommt vom Beleg</StatusBadge>
  if (p.erfuellt) return <StatusBadge tone="positive">Vorhanden</StatusBadge>
  return p.stufe === 'Pflicht' ? <StatusBadge tone="negative">Fehlt</StatusBadge> : <StatusBadge tone="warning">Empfohlen</StatusBadge>
}
