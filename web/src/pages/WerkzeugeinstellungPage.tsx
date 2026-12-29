import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext, getArbeitsplaetze, type Arbeitsplatz } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { feldwert, parseNumber } from '../lib/format'
import { bestaetige } from '../lib/rueckfrage'
import { useUngesichert } from '../lib/ungesichert'
import {
  LAGERORTART, STANDGROESSE, WERKZEUGART, aendereLagerort, aendereWerkzeugeinstellung, getKlassen, getLagerorte, getWerkzeugeinstellung, legeLagerortAn, lies, loescheLagerort, mass, pflegeKlasse, stueck, zeilenkey,
  type Einstellung, type Feldfehler, type Klasse, type Lagerort, type Lagerortart,
} from '../lib/werkzeuge'

const auswahl = (texte: Readonly<Record<string, string>>) => Object.entries(texte).map(([wert, text]) => ({ wert, text }))
const EBENEN = 3
const ebene = (l: Pick<Lagerort, 'pfad'>) => l.pfad.split(' / ').length
const NEUE_KLASSE: Klasse = { schluessel: '', version: 0, abWerk: false, bezeichnung: '', art: 'Sonstiges', standgroessenart: null, standgroesse: null, standgroesseAbWerk: false, merkmale: [], gesperrt: false }
/** „Tieflochbohrer“ → „E_TIEFLOCHBOHRER“; eigene Klassen tragen den Vorsatz, damit spätere mitgelieferte nie zusammenfallen. */
const schluesselAus = (text: string) => `E_${text.toUpperCase().replace(/Ä/g, 'AE').replace(/Ö/g, 'OE').replace(/Ü/g, 'UE').replace(/ß|ẞ/g, 'SS').replace(/[^A-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 30)}`
interface Meldung { tone: Tone; title: string; text?: string }
type Zahlfeld = 'lieferzeitTage' | 'sicherheitTage' | 'verbrauchTage'
const ZAHLEN: readonly Zahlfeld[] = ['lieferzeitTage', 'sicherheitTage', 'verbrauchTage']

/** Werkzeuge einstellen (OWZ1): Lagerorte, Klassen und womit der Meldebestand vorgeschlagen wird. */
export function WerkzeugeinstellungPage() {
  const pflegen = useDarf()('werkzeuge.stamm.aendern')
  const [alt, setAlt] = useState<Einstellung | null>(null)
  const [form, setForm] = useState<Record<Zahlfeld, string>>({ lieferzeitTage: '', sicherheitTage: '', verbrauchTage: '' })
  const [klassen, setKlassen] = useState<readonly Klasse[]>([])
  const [orte, setOrte] = useState<readonly Lagerort[]>([])
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [klasse, setKlasse] = useState<Klasse | null>(null)
  const [ort, setOrt] = useState<{ l: Lagerort | null; eltern: Lagerort | null } | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const uebernimm = (e: Einstellung) => { setAlt(e); setForm({ lieferzeitTage: feldwert(e.lieferzeitTage), sicherheitTage: feldwert(e.sicherheitTage), verbrauchTage: feldwert(e.verbrauchTage) }) }
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getWerkzeugeinstellung(ctrl.signal), getKlassen(ctrl.signal), getLagerorte(ctrl.signal)]).then(([e, k, l]) => { uebernimm(e); setKlassen(k); setOrte(l) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])
  const geaendert = alt !== null && ZAHLEN.some((f) => form[f] !== feldwert(alt[f]))
  useUngesichert(geaendert)
  const sichern = async () => {
    if (!alt || laeuft) return
    const falsch: Record<string, string> = {}
    const werte = Object.fromEntries(ZAHLEN.map((f) => [f, lies(form[f], f, falsch, true)]))
    if (Object.keys(falsch).length > 0) { setFehler(falsch); return }
    setLaeuft(true)
    try {
      uebernimm(await aendereWerkzeugeinstellung({ version: alt.version, ...werte }))
      setFehler({})
      setMeldung({ tone: 'positive', title: 'Einstellungen gesichert.' })
    } catch (e) {
      setFehler(e instanceof ApiError ? e.fields : {})
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
    }
    setLaeuft(false)
  }
  const loesche = async (l: Lagerort) => {
    if (!(await bestaetige({ titel: `${l.pfad} löschen?`, text: 'Das geht nur, solange dort nie etwas gebucht worden ist.', aktion: 'Löschen' }))) return
    try { await loescheLagerort(l); setOrte(await getLagerorte()); setMeldung({ tone: 'positive', title: `${l.pfad} gelöscht.` }) } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) }) }
  }
  const zahl = (feld: Zahlfeld, label: string, hint: string) => (
    <Field id={`owz-${feld}`} label={label} unit="Tage" number short error={fehler[feld]} hint={hint}>
      <input id={`owz-${feld}`} className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={3} readOnly={!pflegen || laeuft} value={form[feld]} onChange={(e) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler({}) }} {...fieldAria(`owz-${feld}`, fehler[feld], hint)} />
    </Field>
  )
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main"><h1 className="tw-objhead-title">Werkzeuge einstellen</h1><p className="tw-objhead-sub">Schränke und Fächer, Klassen und der Vorschlag für den Meldebestand</p></div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip></div> : null}
      </header>
      <div className="tw-listbody">
        <Card title="Lagerorte" id="card-owz-orte" actions={pflegen ? <button type="button" className="tw-btn" onClick={() => setOrt({ l: null, eltern: null })}>Lagerort anlegen</button> : undefined}>
          {orte.length === 0 ? <p className="tw-muted">Noch keine. Mit dem Schrank anfangen, darunter kommen Schubladen und Fächer.</p> : (
            <div className="tw-tabelle-region tw-im-region">
              <table className="tw-table" aria-labelledby="card-owz-orte">
                <thead><tr><th scope="col">Lagerort</th><th scope="col">Liegt dort</th>{pflegen ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
                <tbody>
                  {orte.map((l) => (
                    <tr key={l.id}>
                      <th scope="row" className="tw-cell-wrap"><span className="tw-wz-ebene" data-ebene={ebene(l)}>{l.bezeichnung}</span>{l.gesperrt ? <> <StatusBadge tone="neutral">gesperrt</StatusBadge></> : null}{l.arbeitsplatz ? <span className="tw-caption tw-vo-unten">{`an ${l.arbeitsplatz}`}</span> : null}</th>
                      <td className="tw-nowrap">{l.stueck > 0 ? stueck(l.stueck) : '–'}</td>
                      {pflegen ? (
                        <td className="tw-end tw-cell-wrap">
                          {ebene(l) < EBENEN && !l.gesperrt ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Darunter anlegen: ${l.pfad}`} onClick={() => setOrt({ l: null, eltern: l })}>Darunter …</button> : null}
                          <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${l.pfad} ändern`} onClick={() => setOrt({ l, eltern: null })}>Ändern …</button>
                          {l.stueck === 0 && !orte.some((x) => x.elternId === l.id) ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${l.pfad} löschen`} title="Löschen" onClick={() => void loesche(l)}>×</button> : null}
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
        <Card title="Vorschlag für den Meldebestand" id="card-owz-melden" actions={pflegen ? <button type="submit" form="owz-melden" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft}>Sichern</button> : undefined}>
          <form id="owz-melden" className="tw-form" aria-label="Vorschlag für den Meldebestand" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <div className="tw-form-grid">
              {zahl('lieferzeitTage', 'Lieferzeit', 'Arbeitstage vom Bestellen bis zum Fach, wenn am Werkzeug nichts anderes steht')}
              {zahl('sicherheitTage', 'Sicherheit', 'So viele Arbeitstage soll der Bestand zusätzlich reichen')}
              {zahl('verbrauchTage', 'Verbrauch aus', 'Arbeitstage, die zurückgeschaut wird')}
            </div>
          </form>
        </Card>
        <Card title="Klassen" id="card-owz-klassen" actions={pflegen ? <button type="button" className="tw-btn" onClick={() => setKlasse(NEUE_KLASSE)}>Klasse hinzufügen</button> : undefined}>
          <div className="tw-tabelle-region tw-wz-region">
            <table className="tw-table" aria-labelledby="card-owz-klassen">
              <thead><tr><th scope="col">Klasse</th><th scope="col">Gefragt werden</th><th scope="col">Hält üblicherweise</th>{pflegen ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
              <tbody>
                {klassen.map((k) => (
                  <tr key={k.schluessel}>
                    <th scope="row" className="tw-cell-wrap">{k.bezeichnung}{k.gesperrt ? <> <StatusBadge tone="neutral">gesperrt</StatusBadge></> : null}</th>
                    <td className="tw-cell-wrap">{k.merkmale.map((m) => m.bezeichnung).join(', ') || '–'}</td>
                    <td className="tw-cell-wrap">{k.standgroessenart === null ? '–' : k.standgroesse === null ? `gezählt in ${STANDGROESSE[k.standgroessenart].text}` : <>{mass(k.standgroesse, STANDGROESSE[k.standgroessenart].einheit)}<span className="tw-caption tw-vo-unten">{k.standgroesseAbWerk ? 'Richtwert' : 'eigene Vorgabe'}</span></>}</td>
                    {pflegen ? <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent" aria-label={`${k.bezeichnung} ändern`} onClick={() => setKlasse(k)}>Ändern …</button></td> : null}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      </div>
      {klasse ? <Klassendialog key={klasse.schluessel} k={klasse} vergeben={klassen} onAbbruch={() => setKlasse(null)} onFertig={(neu, name) => { setKlassen(neu); setKlasse(null); setMeldung({ tone: 'positive', title: `„${name}“ gesichert.` }) }} /> : null}
      {ort ? <Ortsdialog l={ort.l} eltern={ort.eltern} onAbbruch={() => setOrt(null)} onFertig={(neu, titel) => { setOrte(neu); setOrt(null); setMeldung({ tone: 'positive', title: titel }) }} /> : null}
    </div>
  )
}

function Ortsdialog({ l, eltern, onFertig, onAbbruch }: { l: Lagerort | null; eltern: Lagerort | null; onFertig: (orte: Lagerort[], titel: string) => void; onAbbruch: () => void }) {
  const vorschlag: Lagerortart = eltern === null ? 'Schrank' : ebene(eltern) === 1 && eltern.art === 'Schrank' ? 'Schublade' : 'Fach'
  const [form, setForm] = useState({ art: (l?.art ?? vorschlag) as string, bezeichnung: l?.bezeichnung ?? LAGERORTART[vorschlag], anzahl: '1', arbeitsplatz: l?.arbeitsplatz ?? '', gesperrt: l?.gesperrt ?? false })
  const [plaetze, setPlaetze] = useState<readonly Arbeitsplatz[]>([])
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getArbeitsplaetze(ctrl.signal).then(setPlaetze, () => undefined)
    return () => ctrl.abort()
  }, [])
  const setze = (teil: Partial<typeof form>) => { setForm((f) => ({ ...f, ...teil })); setFehler({}) }
  const sichern = async () => {
    if (laeuft) return
    const falsch: Record<string, string> = {}
    const anzahl = lies(form.anzahl, 'anzahl', falsch, true)
    if (Object.keys(falsch).length > 0) { setFehler(falsch); return }
    setLaeuft(true)
    const eingabe = { version: l?.version ?? 0, elternId: l ? l.elternId : eltern?.id ?? null, art: form.art, bezeichnung: form.bezeichnung.trim(), arbeitsplatz: form.arbeitsplatz || null, gesperrt: form.gesperrt }
    try {
      if (l) onFertig(await aendereLagerort(l.id, eingabe), `„${form.bezeichnung.trim()}“ gesichert.`)
      else onFertig(await legeLagerortAn({ ...eingabe, anzahl }), (anzahl ?? 1) > 1 ? `${anzahl} Lagerorte angelegt.` : `„${form.bezeichnung.trim()}“ angelegt.`)
    } catch (e) { setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? e.fields : { alles: fehlertext(e) }); setLaeuft(false) }
  }
  const mehrere = !l && parseNumber(form.anzahl) > 1
  return (
    <Dialog id="owz-ort" titel={l ? `${l.pfad} ändern` : eltern ? `Unter ${eltern.pfad} anlegen` : 'Lagerort anlegen'} onAbbruch={onAbbruch} formular>
      {fehler.alles ?? fehler.elternId ? <MessageStrip tone="negative" title="Nicht gesichert.">{fehler.alles ?? fehler.elternId}</MessageStrip> : null}
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        <div className="tw-form-grid">
          <Field id="owz-o-art" label="Art" error={fehler.art}><Auswahlliste id="owz-o-art" value={form.art} eintraege={auswahl(LAGERORTART)} onChange={(e) => setze({ art: e.target.value, ...(Object.values(LAGERORTART).includes(form.bezeichnung) && e.target.value !== 'Maschine' ? { bezeichnung: LAGERORTART[e.target.value as Lagerortart] } : {}) })} {...fieldAria('owz-o-art', fehler.art)} /></Field>
          <Field id="owz-o-bezeichnung" label="Name" required error={fehler.bezeichnung} hint={mehrere ? `Es entstehen „${form.bezeichnung.trim()} 1“ bis „${form.bezeichnung.trim()} ${form.anzahl.trim()}“` : undefined}>
            <input id="owz-o-bezeichnung" className="tw-input" data-startfokus maxLength={60} autoComplete="off" aria-required="true" value={form.bezeichnung} onChange={(e) => setze({ bezeichnung: e.target.value })} {...fieldAria('owz-o-bezeichnung', fehler.bezeichnung, mehrere ? 'hint' : undefined)} />
          </Field>
          {l ? null : <Field id="owz-o-anzahl" label="Wie viele" number error={fehler.anzahl}><input id="owz-o-anzahl" className="tw-input tw-input-end" inputMode="numeric" maxLength={3} autoComplete="off" value={form.anzahl} onChange={(e) => setze({ anzahl: e.target.value })} {...fieldAria('owz-o-anzahl', fehler.anzahl)} /></Field>}
          {form.art === 'Maschine' || form.arbeitsplatz ? <Field id="owz-o-arbeitsplatz" label="Maschine" error={fehler.arbeitsplatz}><Auswahlliste id="owz-o-arbeitsplatz" filter leer="Keine" keineTreffer="Kein Arbeitsplatz gefunden." value={form.arbeitsplatz} onChange={(e) => setze({ arbeitsplatz: e.target.value })} eintraege={plaetze.map((p) => ({ wert: p.nummer, text: `${p.nummer} · ${p.bezeichnung}` }))} {...fieldAria('owz-o-arbeitsplatz', fehler.arbeitsplatz)} /></Field> : null}
        </div>
        {l ? <label className="tw-check"><input type="checkbox" checked={form.gesperrt} onChange={(e) => setze({ gesperrt: e.target.checked })} />Nicht mehr verwenden, auch alles darunter</label> : null}
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>{l ? 'Sichern' : 'Anlegen'}</button></div>
      </form>
    </Dialog>
  )
}

function Klassendialog({ k, vergeben, onFertig, onAbbruch }: { k: Klasse; vergeben: readonly Klasse[]; onFertig: (klassen: Klasse[], name: string) => void; onAbbruch: () => void }) {
  const [form, setForm] = useState(() => ({ bezeichnung: k.bezeichnung, art: k.art as string, standgroessenart: (k.standgroessenart ?? '') as string, standgroesse: feldwert(k.standgroesse), gesperrt: k.gesperrt, merkmale: k.merkmale.map((m) => ({ key: zeilenkey(), kuerzel: m.kuerzel, bezeichnung: m.bezeichnung, einheit: m.einheit ?? '', istText: m.istText })) }))
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [laeuft, setLaeuft] = useState(false)
  const setze = (teil: Partial<typeof form>) => { setForm((f) => ({ ...f, ...teil })); setFehler({}) }
  const setzeMerkmal = (key: string, teil: object) => setze({ merkmale: form.merkmale.map((m) => (m.key === key ? { ...m, ...teil } : m)) })
  const sichern = async () => {
    if (laeuft) return
    const falsch: Record<string, string> = {}
    const standgroesse = form.standgroessenart ? lies(form.standgroesse, 'standgroesse', falsch) : null
    if (!form.bezeichnung.trim()) falsch.bezeichnung = 'Bitte einen Namen eintragen.'
    if (Object.keys(falsch).length > 0) { setFehler(falsch); return }
    let schluessel = k.schluessel
    if (!schluessel) for (let n = 1; !schluessel || vergeben.some((x) => x.schluessel === schluessel); n++) schluessel = schluesselAus(form.bezeichnung) + (n > 1 ? `_${n}` : '')
    setLaeuft(true)
    try {
      onFertig(await pflegeKlasse(schluessel, { version: k.version, bezeichnung: form.bezeichnung.trim(), art: form.art, standgroessenart: form.standgroessenart || null, standgroesse, gesperrt: form.gesperrt,
        merkmale: form.merkmale.filter((m) => m.kuerzel.trim() || m.bezeichnung.trim()).map((m) => ({ kuerzel: m.kuerzel.trim().toUpperCase(), bezeichnung: m.bezeichnung.trim(), einheit: m.einheit.trim() || null, istText: m.istText })) }), form.bezeichnung.trim())
    } catch (e) { setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? e.fields : { alles: fehlertext(e) }); setLaeuft(false) }
  }
  const einheit = form.standgroessenart ? STANDGROESSE[form.standgroessenart as keyof typeof STANDGROESSE].einheit : ''
  const bekannt = ['alles', 'schluessel'].map((f) => fehler[f]).find(Boolean) ?? Object.entries(fehler).find(([f]) => f.startsWith('merkmale'))?.[1]
  return (
    <Dialog id="owz-klasse" titel={k.schluessel ? `${k.bezeichnung} ändern` : 'Klasse hinzufügen'} onAbbruch={onAbbruch} formular>
      {bekannt ? <MessageStrip tone="negative" title="Nicht gesichert.">{bekannt}</MessageStrip> : null}
      <form className="tw-form tw-wz-klasse" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        <div className="tw-form-grid">
          <Field id="owz-k-bezeichnung" label="Name" required error={fehler.bezeichnung}><input id="owz-k-bezeichnung" className="tw-input" data-startfokus maxLength={80} autoComplete="off" aria-required="true" value={form.bezeichnung} onChange={(e) => setze({ bezeichnung: e.target.value })} {...fieldAria('owz-k-bezeichnung', fehler.bezeichnung)} /></Field>
          <Field id="owz-k-art" label="Gehört zu" error={fehler.art} hint="Danach richtet sich der Nummernbereich"><Auswahlliste id="owz-k-art" value={form.art} eintraege={auswahl(WERKZEUGART)} onChange={(e) => setze({ art: e.target.value })} {...fieldAria('owz-k-art', fehler.art, 'hint')} /></Field>
          <Field id="owz-k-standart" label="Abnutzung gezählt in" error={fehler.standgroessenart}><Auswahlliste id="owz-k-standart" leer="nutzt sich nicht ab" value={form.standgroessenart} eintraege={Object.entries(STANDGROESSE).map(([wert, x]) => ({ wert, text: x.text }))} onChange={(e) => setze({ standgroessenart: e.target.value })} {...fieldAria('owz-k-standart', fehler.standgroessenart)} /></Field>
          {form.standgroessenart ? <Field id="owz-k-stand" label="Hält üblicherweise" unit={einheit} number error={fehler.standgroesse}><input id="owz-k-stand" className="tw-input tw-input-end" inputMode="decimal" maxLength={12} autoComplete="off" value={form.standgroesse} onChange={(e) => setze({ standgroesse: e.target.value })} {...fieldAria('owz-k-stand', fehler.standgroesse)} /></Field> : null}
        </div>
        <fieldset className="tw-wz-wahl">
          <legend className="tw-label">Gefragt werden</legend>
          {form.merkmale.map((m, i) => (
            <div key={m.key} className="tw-wz-merkmal">
              <input className="tw-input-cell tw-mono" aria-label={`Kürzel ${i + 1}`} placeholder="Kürzel" maxLength={10} autoComplete="off" value={m.kuerzel} onChange={(e) => setzeMerkmal(m.key, { kuerzel: e.target.value })} />
              <input className="tw-input-cell" aria-label={`Merkmal ${i + 1}`} placeholder="Name" maxLength={60} autoComplete="off" value={m.bezeichnung} onChange={(e) => setzeMerkmal(m.key, { bezeichnung: e.target.value })} />
              <input className="tw-input-cell" aria-label={`Einheit ${i + 1}`} placeholder="Einheit" maxLength={10} autoComplete="off" disabled={m.istText} value={m.einheit} onChange={(e) => setzeMerkmal(m.key, { einheit: e.target.value })} />
              <label className="tw-check"><input type="checkbox" checked={m.istText} onChange={(e) => setzeMerkmal(m.key, { istText: e.target.checked, ...(e.target.checked ? { einheit: '' } : {}) })} />Text</label>
              <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Merkmal ${i + 1} entfernen`} title="Entfernen" onClick={() => setze({ merkmale: form.merkmale.filter((x) => x.key !== m.key) })}>×</button>
            </div>
          ))}
          <button type="button" className="tw-btn" onClick={() => setze({ merkmale: [...form.merkmale, { key: zeilenkey(), kuerzel: '', bezeichnung: '', einheit: 'mm', istText: false }] })}>Merkmal hinzufügen</button>
        </fieldset>
        <label className="tw-check"><input type="checkbox" checked={form.gesperrt} onChange={(e) => setze({ gesperrt: e.target.checked })} />Nicht mehr zur Wahl stellen</label>
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Sichern</button></div>
      </form>
    </Dialog>
  )
}
