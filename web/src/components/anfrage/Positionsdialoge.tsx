import { useCallback, useId, useState, type ReactNode } from 'react'
import { ApiError, fehlertext, type SchemaAuswahl } from '../../lib/api'
import { getPositionsaenderungen, mengenAus, schemaAus, schemaWert, updatePosition, type Anfragemappe, type Eigenangabe, type Grund, type Position } from '../../lib/anfragen'
import { istOhneZeichnung } from '../../lib/vorartikel'
import { formatDate } from '../../lib/datum'
import { mitFehlerfokus } from '../../lib/fokus'
import { formatNumber, parseNumber, zahlmeldung } from '../../lib/format'
import { Aenderungen } from '../Aenderungen'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

type Fehler = Readonly<Record<string, string>>

/** Eingabedialog der Anfrage: sichert sofort, Fehler am Feld. Scheitert es, bleiben die Eingaben stehen. */
function Eingabedialog({ id, titel, text, aktion, negativ = false, onSichern, onFertig, onAbbruch, children }: {
  id: string
  titel: string
  text?: string
  aktion: string
  negativ?: boolean
  /** Prüft und sendet; Meldungen vor dem Senden als Ergebnis zurückgeben. */
  onSichern: () => Promise<Anfragemappe | Fehler>
  onFertig: (a: Anfragemappe) => void
  onAbbruch: () => void
  children: (fehler: Fehler) => ReactNode
}) {
  const [fehler, setFehler] = useState<Fehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const sichern = async () => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try {
      const r = await onSichern()
      if ('positionen' in r && 'fortschritt' in r) { onFertig(r as Anfragemappe); return }
      mitFehlerfokus(() => setFehler(r as Fehler))
    } catch (e) {
      mitFehlerfokus(() => setFehler(e instanceof ApiError ? e.fields : {}))
      setMeldung(fehlertext(e))
    }
    setLaeuft(false)
  }
  return (
    <Dialog id={id} formular titel={titel} text={text} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        {children(fehler)}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className={`tw-btn ${negativ ? 'tw-btn-negative' : 'tw-btn-emphasized'}`} disabled={laeuft}>{aktion}</button>
        </div>
      </form>
    </Dialog>
  )
}

/** Grund aus der Liste mit Erläuterung: Rückfrage, nicht machbar, verloren, abgelehnt. */
export function Grunddialog({ titel, text, aktion, negativ, gruende, feld = 'Erläuterung', onSichern, onFertig, onAbbruch }: {
  titel: string
  text?: string
  aktion: string
  negativ?: boolean
  gruende: readonly Grund[]
  feld?: string
  onSichern: (grund: string, text: string) => Promise<Anfragemappe>
  onFertig: (a: Anfragemappe) => void
  onAbbruch: () => void
}) {
  const [grund, setGrund] = useState('')
  const [notiz, setNotiz] = useState('')
  const pflicht = gruende.find((g) => g.kennung === grund)?.textPflicht === true
  return (
    <Eingabedialog id="an-grunddialog" titel={titel} text={text} aktion={aktion} negativ={negativ} onFertig={onFertig} onAbbruch={onAbbruch}
      onSichern={async (): Promise<Anfragemappe | Fehler> => {
        if (!grund) return { grund: 'Einen Grund wählen.' }
        if (pflicht && !notiz.trim()) return { text: 'Bitte in einem Satz erläutern.' }
        return onSichern(grund, notiz.trim())
      }}>
      {(fehler) => (
        <>
          <Field id="an-grund" label="Grund" required error={fehler.grund}>
            <Auswahlliste id="an-grund" value={grund} placeholder="Wählen …" onChange={(e) => setGrund(e.target.value)} eintraege={gruende.map((g) => ({ wert: g.kennung, text: g.text }))} aria-required="true" {...fieldAria('an-grund', fehler.grund)} />
          </Field>
          <Field id="an-grundtext" label={feld} required={pflicht} error={fehler.text}>
            <textarea id="an-grundtext" className="tw-input" rows={3} maxLength={500} value={notiz} onChange={(e) => setNotiz(e.target.value)} {...fieldAria('an-grundtext', fehler.text)} />
          </Field>
        </>
      )}
    </Eingabedialog>
  )
}

/** Ein Text: Antwort auf die Rückfrage oder nachgereichter Index. */
export function Textdialog({ titel, text, aktion, feld, hinweis, kurz = false, onSichern, onFertig, onAbbruch }: {
  titel: string
  text?: string
  aktion: string
  feld: string
  hinweis?: string
  /** Kurze Angabe (Index) statt eines Satzes. */
  kurz?: boolean
  onSichern: (text: string) => Promise<Anfragemappe>
  onFertig: (a: Anfragemappe) => void
  onAbbruch: () => void
}) {
  const [wert, setWert] = useState('')
  return (
    <Eingabedialog id="an-textdialog" titel={titel} text={text} aktion={aktion} onFertig={onFertig} onAbbruch={onAbbruch} onSichern={async () => (wert.trim() ? onSichern(wert.trim()) : { text: `${feld} fehlt.` })}>
      {(f) => {
        const fehler = f.text ?? f.index
        const gemeinsam = { id: 'an-text', value: wert, 'data-startfokus': true, 'aria-required': true, onChange: (e: { target: { value: string } }) => setWert(e.target.value), ...fieldAria('an-text', fehler, hinweis) }
        return (
          <Field id="an-text" label={feld} required error={fehler} hint={hinweis}>
            {kurz ? <input className="tw-input tw-mono" maxLength={10} autoComplete="off" {...gemeinsam} /> : <textarea className="tw-input" rows={3} maxLength={500} {...gemeinsam} />}
          </Field>
        )
      }}
    </Eingabedialog>
  )
}

/** Zu einem Teil ohne Zeichnung kam die Zeichnung. */
export function Zeichnungsdialog({ position: p, onSichern, onFertig, onAbbruch }: {
  position: Position
  onSichern: (nummer: string, index: string) => Promise<Anfragemappe>
  onFertig: (a: Anfragemappe) => void
  onAbbruch: () => void
}) {
  const [nummer, setNummer] = useState('')
  const [index, setIndex] = useState('')
  return (
    <Eingabedialog id="an-zeichnungsdialog" titel={`Zeichnung zu Position ${p.position}`} text={`${p.bezeichnung}: Die Zeichnungsnummer ersetzt ${p.zeichnungsnummer} am Artikel ${p.artikel}, in der Anfrage und in der Kalkulation.`} aktion="Zeichnung eintragen"
      onFertig={onFertig} onAbbruch={onAbbruch} onSichern={async () => (nummer.trim() ? onSichern(nummer.trim(), index.trim()) : { zeichnungsnummer: 'Die Zeichnungsnummer fehlt.' })}>
      {(fehler) => (
        <>
          <Field id="an-zeichnung" label="Zeichnungsnummer" required error={fehler.zeichnungsnummer}>
            <input id="an-zeichnung" className="tw-input tw-mono" maxLength={40} autoComplete="off" data-startfokus aria-required="true" value={nummer} onChange={(e) => setNummer(e.target.value)} {...fieldAria('an-zeichnung', fehler.zeichnungsnummer)} />
          </Field>
          <Field id="an-zeichnungsindex" label="Index" error={fehler.index} hint="Leer lassen, wenn keiner auf der Zeichnung steht; dann entsteht eine Rückfrage.">
            <input id="an-zeichnungsindex" className="tw-input tw-mono" maxLength={10} autoComplete="off" value={index} onChange={(e) => setIndex(e.target.value)} {...fieldAria('an-zeichnungsindex', fehler.index, 'Leer lassen, wenn keiner auf der Zeichnung steht; dann entsteht eine Rückfrage.')} />
          </Field>
        </>
      )}
    </Eingabedialog>
  )
}

const zahl = (t: string): number | null => { const n = parseNumber(t); return n >= 0 ? n : null }

/** Angaben der Position, eigene Mengen und Termine, Änderungsprotokoll. */
export function Positionsdialog({ mappe, position: p, schemata, preiseinheiten, nurLesen, onFertig, onAbbruch }: {
  mappe: Anfragemappe
  position: Position
  schemata: readonly SchemaAuswahl[]
  preiseinheiten: readonly number[]
  nurLesen: boolean
  onFertig: (a: Anfragemappe) => void
  onAbbruch: () => void
}) {
  const ids = useId()
  const [f, setF] = useState({
    bezeichnung: p.bezeichnung, werkstoff: p.werkstoff ?? '', oberflaeche: p.oberflaeche ?? '', gewicht: p.gewichtKg === null ? '' : formatNumber(p.gewichtKg, 6).replace(/,?0+$/, ''), kundenSachnummer: p.kundenSachnummer ?? '', bemerkung: p.bemerkung ?? '',
    staffel: p.eigen?.staffelmengen?.join(' ') ?? '', hauptmenge: p.eigen?.hauptmenge?.toString() ?? '', preiseinheit: p.eigen?.preiseinheit?.toString() ?? '', schema: schemaWert(p.eigen?.kalkulationsschema ?? null),
    wunschtermin: p.wunschtermin ?? '', lieferzeit: p.lieferzeitAt?.toString() ?? '', index: p.index,
  })
  const [beigestellt, setBeigestellt] = useState(p.beigestellt === true)
  const laden = useCallback((signal: AbortSignal) => getPositionsaenderungen(mappe.id, p.id, signal), [mappe.id, p.id])
  const v = mappe.vorgabe
  const sichern = async (): Promise<Anfragemappe | Fehler> => {
    const fehler: Record<string, string> = {}
    const staffel = mengenAus(f.staffel)
    if (staffel === null) fehler.staffelmengen = 'Nur ganze Zahlen, z. B. 10 50 200.'
    const [haupt, gewicht, lieferzeit] = [f.hauptmenge, f.gewicht, f.lieferzeit].map((t) => (t.trim() ? zahl(t) : undefined))
    if (haupt === null || (haupt !== undefined && !Number.isInteger(haupt))) fehler.hauptmenge = 'Eine ganze Zahl.'
    if (gewicht === null) fehler.gewichtKg = zahlmeldung(f.gewicht, 'Eine Zahl, z. B. 1,41.')
    if (lieferzeit === null || (lieferzeit !== undefined && !Number.isInteger(lieferzeit))) fehler.lieferzeitAt = 'Ganze Arbeitstage.'
    if (Object.keys(fehler).length > 0) return fehler
    const eigen: Eigenangabe = { staffelmengen: staffel?.length ? staffel : null, hauptmenge: haupt ?? null, preiseinheit: f.preiseinheit ? Number(f.preiseinheit) : null, kalkulationsschema: schemaAus(f.schema) }
    const leer = (t: string) => t.trim() || null
    return updatePosition(mappe.id, p, {
      bezeichnung: f.bezeichnung.trim(), werkstoff: leer(f.werkstoff), oberflaeche: leer(f.oberflaeche), gewichtKg: gewicht ?? null, kundenSachnummer: leer(f.kundenSachnummer), bemerkung: leer(f.bemerkung),
      eigen: Object.values(eigen).some((x) => x !== null) ? eigen : null, wunschtermin: leer(f.wunschtermin), lieferzeitAt: lieferzeit ?? null, beigestellt,
      ...(!p.indexOffen && f.index.trim() !== p.index ? { index: f.index.trim() } : {}),
    })
  }
  const feld = (name: keyof typeof f, label: string, fehler: Fehler, mehr: { unit?: string; hint?: string; max?: number; type?: string; ende?: boolean; schluessel?: string; mono?: boolean } = {}) => {
    const id = `${ids}-${name}`
    const e = fehler[mehr.schluessel ?? name]
    return (
      <Field id={id} label={label} unit={mehr.unit} hint={mehr.hint} error={e} required={name === 'bezeichnung'}>
        <input id={id} className={['tw-input', mehr.ende ? 'tw-input-end' : '', mehr.mono ? 'tw-mono' : ''].filter(Boolean).join(' ')} type={mehr.type} maxLength={mehr.max} autoComplete="off" value={f[name]} data-startfokus={name === 'bezeichnung' ? true : undefined}
          onChange={(x) => { const wert = x.target.value; setF((alt) => ({ ...alt, [name]: wert })) }} {...fieldAria(id, e, mehr.hint)} />
      </Field>
    )
  }
  const inhalt = (fehler: Fehler) => (
    <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen}>
      <div className="tw-form-grid">
        <div className="tw-field-wide">{feld('bezeichnung', 'Bezeichnung', fehler, { max: 120 })}</div>
        {feld('werkstoff', 'Werkstoff laut Zeichnung', fehler, { max: 100 })}
        {feld('oberflaeche', 'Oberfläche laut Zeichnung', fehler, { max: 100 })}
        {p.indexOffen || istOhneZeichnung(p.index) ? null : feld('index', 'Zeichnungsindex', fehler, { max: 10, mono: true })}
        <label className="tw-check"><input type="checkbox" checked={beigestellt} onChange={(e) => setBeigestellt(e.target.checked)} />Material wird vom Kunden beigestellt</label>
        {feld('gewicht', 'Gewicht laut Zeichnung', fehler, { unit: 'kg', ende: true, schluessel: 'gewichtKg' })}
        {feld('kundenSachnummer', 'Kunden-Sachnummer', fehler, { max: 40, mono: true })}
        {feld('staffel', 'Eigene Mengen', fehler, { unit: 'Stk', schluessel: 'staffelmengen', hint: `Eine Zahl: nur diese Menge. Leer: wie alle (${v.staffelmengen.join(' / ')})` })}
        {feld('hauptmenge', 'Preis in der Liste bei', fehler, { unit: 'Stk', ende: true, hint: `Leer: ${formatNumber(v.hauptmenge, 0)}` })}
        <Field id={`${ids}-pe`} label="Eigene Preiseinheit" unit="Stk" error={fehler.preiseinheit}>
          <Auswahlliste id={`${ids}-pe`} leer={`Wie Anfrage (${v.preiseinheit})`} value={f.preiseinheit} onChange={(e) => { const wert = e.target.value; setF((alt) => ({ ...alt, preiseinheit: wert })) }} eintraege={preiseinheiten.map((n) => ({ wert: String(n), text: formatNumber(n, 0) }))} />
        </Field>
        <Field id={`${ids}-schema`} label="Eigenes Kalkulationsschema" error={fehler.kalkulationsschema}>
          <Auswahlliste id={`${ids}-schema`} leer="Wie Anfrage" value={f.schema} onChange={(e) => { const wert = e.target.value; setF((alt) => ({ ...alt, schema: wert })) }} eintraege={schemata.map((s) => ({ wert: `${s.kennung}/${s.schemaVersion}`, text: `${s.kennung} ${s.schemaVersion}` }))} />
        </Field>
        {feld('wunschtermin', 'Wunschtermin', fehler, { type: 'date', hint: mappe.wunschtermin ? `Leer: ${formatDate(mappe.wunschtermin)} aus der Anfrage` : undefined })}
        {feld('lieferzeit', 'Unsere Lieferzeit', fehler, { unit: 'Arbeitstage', ende: true, schluessel: 'lieferzeitAt' })}
        <div className="tw-field-wide">{feld('bemerkung', 'Bemerkung', fehler, { max: 200 })}</div>
      </div>
    </fieldset>
  )
  const titel = `Position ${p.position}: ${istOhneZeichnung(p.index) ? 'ohne Zeichnung' : `${p.zeichnungsnummer}, Index ${p.indexOffen ? 'offen' : p.index}`}`
  const protokoll = <Aenderungen laden={laden} stand={`${p.id}-${p.version}`} />
  return nurLesen ? (
    <Dialog id="an-position" formular titel={titel} onAbbruch={onAbbruch}>
      <div className="tw-form">
        {inhalt({})}
        {protokoll}
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" data-startfokus onClick={onAbbruch}>Schließen</button></div>
      </div>
    </Dialog>
  ) : (
    <Eingabedialog id="an-position" titel={titel} aktion="Sichern" onSichern={sichern} onFertig={onFertig} onAbbruch={onAbbruch}>{(fehler) => <>{inhalt(fehler)}{protokoll}</>}</Eingabedialog>
  )
}
