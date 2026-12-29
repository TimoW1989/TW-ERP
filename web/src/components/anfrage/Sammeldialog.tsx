import { useState } from 'react'
import { ApiError, fehlertext, type SchemaAuswahl } from '../../lib/api'
import { fuehreSammelaenderungAus, ganz, mengenAus, schemaAus, zeigeSammelaenderung, type Anfragemappe, type Position, type Sammelaenderung, type Sammelpreis, type Sammelvorschau } from '../../lib/anfragen'
import { useDarf } from '../../lib/berechtigungen'
import { mitFehlerfokus } from '../../lib/fokus'
import { formatNumber } from '../../lib/format'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const preis = (p: Sammelpreis | null) => (p ? `${formatNumber(p.preisJePreiseinheit)} €${p.preiseinheit > 1 ? ` je ${formatNumber(p.preiseinheit, 0)} Stk` : ''} bei ${formatNumber(p.menge, 0)}` : '–')

/**
 * Staffel, Schema oder Preisstand für mehrere Positionen: erst die Vorschau mit altem und neuem Preis, dann genau das ausführen. Ändert inzwischen jemand eine der
 * Positionen, bleibt alles, wie es ist.
 */
export function Sammeldialog({ mappe, positionen, schemata, onFertig, onAbbruch }: {
  mappe: Anfragemappe
  positionen: readonly Position[]
  schemata: readonly SchemaAuswahl[]
  onFertig: (a: Anfragemappe, anzahl: number) => void
  onAbbruch: () => void
}) {
  // Ohne das Recht weist der Server den Schemawechsel einer Kalkulation ab.
  const darfSchema = useDarf()('kalkulation.zuschlaege.aendern')
  const [f, setF] = useState({ staffel: '', hauptmenge: '', schema: '', richtpreise: false })
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  /** Vorschau zu genau dieser Eingabe; jede Änderung daran verwirft sie. */
  const [vorschau, setVorschau] = useState<{ e: Sammelaenderung; v: Sammelvorschau } | null>(null)
  const setze = (teil: Partial<typeof f>) => { setF((alt) => ({ ...alt, ...teil })); setVorschau(null); setFehler({}); setMeldung(null) }
  const zeilen = vorschau?.v.zeilen.filter((z) => z.hindernis === null && z.aenderungen.length > 0) ?? []

  const sende = async () => {
    if (laeuft) return
    const staffel = mengenAus(f.staffel)
    const haupt = f.hauptmenge.trim() ? ganz(f.hauptmenge) ?? 0 : null
    const offen: Record<string, string> = {}
    if (staffel === null) offen.staffelmengen = 'Nur ganze Zahlen, z. B. 10 50 200.'
    if (haupt !== null && !(Number.isInteger(haupt) && haupt > 0)) offen.hauptmenge = 'Eine ganze Zahl größer 0.'
    if (Object.keys(offen).length > 0) { mitFehlerfokus(() => setFehler(offen)); return }
    const e: Sammelaenderung = { staffelmengen: staffel?.length ? staffel : undefined, hauptmenge: haupt, kalkulationsschema: schemaAus(f.schema), richtpreise: f.richtpreise }
    setLaeuft(true)
    setMeldung(null)
    try {
      if (vorschau) { onFertig(await fuehreSammelaenderungAus(mappe.id, zeilen, vorschau.e), zeilen.length); return }
      setVorschau({ e, v: await zeigeSammelaenderung(mappe.id, positionen, e) })
    } catch (x) {
      if (x instanceof ApiError && x.status === 409) setVorschau(null)
      mitFehlerfokus(() => setFehler(x instanceof ApiError ? x.fields : {}))
      setMeldung(fehlertext(x))
    }
    setLaeuft(false)
  }
  const bleiben = (vorschau?.v.zeilen.length ?? 0) - zeilen.length
  return (
    <Dialog id="an-sammel" formular titel={positionen.length === 1 ? `Position ${positionen[0]?.position ?? ''} ändern` : `${positionen.length} Positionen ändern`} text="Was leer bleibt, ändert sich nicht. Gesichert wird erst nach der Vorschau." onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sende() }}>
        {meldung ? <MessageStrip tone="negative" title="Nichts geändert.">{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          <Field id="sa-staffel" label="Mengen" unit="Stk" error={fehler.staffelmengen} hint={`Anfrage: ${mappe.vorgabe.staffelmengen.join(' / ')}`}>
            <input id="sa-staffel" className="tw-input" data-startfokus autoComplete="off" value={f.staffel} onChange={(e) => setze({ staffel: e.target.value })} {...fieldAria('sa-staffel', fehler.staffelmengen, 'hint')} />
          </Field>
          <Field id="sa-hauptmenge" label="Preis in der Liste bei" unit="Stk" number error={fehler.hauptmenge} hint={`Anfrage: ${formatNumber(mappe.vorgabe.hauptmenge, 0)}`}>
            <input id="sa-hauptmenge" className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" value={f.hauptmenge} onChange={(e) => setze({ hauptmenge: e.target.value })} {...fieldAria('sa-hauptmenge', fehler.hauptmenge, 'hint')} />
          </Field>
          {darfSchema ? (
            <Field id="sa-schema" label="Kalkulationsschema" error={fehler.kalkulationsschema}>
              <Auswahlliste id="sa-schema" leer="Bleibt" value={f.schema} onChange={(e) => setze({ schema: e.target.value })} eintraege={schemata.map((s) => ({ wert: `${s.kennung}/${s.schemaVersion}`, text: `${s.kennung} ${s.schemaVersion}` }))} />
            </Field>
          ) : null}
          <label className="tw-check"><input type="checkbox" checked={f.richtpreise} onChange={(e) => setze({ richtpreise: e.target.checked })} />Preise für Material und Fremdleistungen auf heutigen Stand</label>
        </div>
        {vorschau ? (
          <div className="tw-tabelle-region tw-sammel-vorschau" tabIndex={0} role="group" aria-label="Vorschau">
            <table className="tw-table">
              <thead><tr><th scope="col" className="tw-end">Pos.</th><th scope="col">Teil und Änderung</th><th scope="col" className="tw-end">Preis bisher</th><th scope="col" className="tw-end">Preis neu</th></tr></thead>
              <tbody>
                {vorschau.v.zeilen.map((z) => (
                  <tr key={z.id}>
                    <td className="tw-end">{z.position}</td>
                    <td className="tw-cell-wrap">
                      <span className="tw-mono">{z.zeichnungsnummer}</span> {z.bezeichnung}
                      {z.hindernis ? <span className="tw-an-zusatz tw-an-warnung">{`Bleibt unverändert: ${z.hindernis}`}</span> : z.aenderungen.length === 0 ? <span className="tw-an-zusatz">Schon auf diesem Stand</span> : z.aenderungen.map((a) => <span key={a} className="tw-an-zusatz">{a}</span>)}
                    </td>
                    <td className="tw-end">{preis(z.vorher)}</td>
                    <td className="tw-end">{z.hindernis || z.aenderungen.length === 0 ? '–' : preis(z.nachher)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : null}
        {vorschau ? <p role="status">{`${zeilen.length === 0 ? 'Keine Position ändert sich' : zeilen.length === 1 ? 'Eine Position ändert sich' : `${zeilen.length} Positionen ändern sich`}${bleiben > 0 ? `, ${bleiben} ${bleiben === 1 ? 'bleibt' : 'bleiben'}` : ''}.`}</p> : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft || (vorschau !== null && zeilen.length === 0)}>{vorschau ? 'Ändern' : 'Vorschau'}</button>
        </div>
      </form>
    </Dialog>
  )
}
