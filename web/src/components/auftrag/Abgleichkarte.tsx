import { useEffect, useState } from 'react'
import type { Feldfehler } from '../../lib/angebot'
import { ENTSCHEIDUNG, liefert, MERKMAL, type Abweichung, type AbweichungEingabe, type Abweichungsentscheidung, type Abweichungsmerkmal, type Auftrag, type Auftragsposition } from '../../lib/auftrag'
import { formatDate, formatTag } from '../../lib/datum'
import { feldwert, formatNumber, parseNumber, zahlmeldung } from '../../lib/format'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'

const ZAHLEN = new Intl.NumberFormat('de-DE')
const KOPF: readonly Abweichungsmerkmal[] = ['Zahlungsbedingung', 'Lieferbedingung', 'Sonstiges']
const NUR_MIT_PREIS: readonly Abweichungsmerkmal[] = ['Preis', 'Zahlungsbedingung', 'Sonstiges']
const ANDERES_TEIL: readonly Abweichungsmerkmal[] = ['Zeichnung', 'Werkstoff', 'Oberflaeche']
const KNOPF: Readonly<Partial<Record<Abweichungsentscheidung, string>>> = { Uebernommen: 'Übernehmen', UnserWertBleibt: 'Unser Wert bleibt', Rueckfrage: 'Beim Kunden nachfragen', ZurKenntnis: 'Gelesen' }
const NUR_KOPF = '0'

/** Was sich an einer Position vergleichen lässt; der Server prüft dieselbe Regel. */
function merkmale(p: Auftragsposition | undefined, preise: boolean): Abweichungsmerkmal[] {
  const alle: readonly Abweichungsmerkmal[] = !p ? KOPF : [...(p.art === 'Text' ? [] : ['Preis' as const]), ...(liefert(p.art) ? ['Menge' as const] : []), ...(p.art === 'Fertigteil' || p.art === 'Frei' ? ['Index' as const, 'Zeichnung' as const] : []),
    ...(liefert(p.art) ? ['Werkstoff' as const, 'Oberflaeche' as const] : []), 'Sonstiges']
  return alle.filter((m) => preise || !NUR_MIT_PREIS.includes(m))
}
/** Womit sich eine Abweichung entscheiden lässt. Ein anderes Teil lässt sich nicht übernehmen. */
const entscheidungen = (m: Abweichungsmerkmal): Abweichungsentscheidung[] =>
  m === 'Termin' ? [] : m === 'Sonstiges' ? ['ZurKenntnis', 'Rueckfrage'] : ANDERES_TEIL.includes(m) ? ['UnserWertBleibt', 'Rueckfrage'] : ['Uebernommen', 'UnserWertBleibt', 'Rueckfrage']

function wert(x: Abweichung, laut: boolean, waehrung: string): string {
  const [zahl, je, tag, text] = laut ? [x.lautZahl, x.lautJe, x.lautTag, x.lautBestellung] : [x.unserZahl, x.unserJe, x.unserTag, x.unserWert]
  if (x.merkmal === 'Preis') return zahl === null ? 'kein Preis' : `${formatNumber(zahl)} ${waehrung} je ${ZAHLEN.format(je)}`
  if (x.merkmal === 'Menge') return zahl === null ? '–' : feldwert(zahl)
  if (x.merkmal === 'Termin') return tag ? formatDate(tag) : 'Lieferzeit ab Materialeingang'
  return text ?? '–'
}
const vorzeichen = (n: number, text: string) => (n > 0 ? `+${text}` : text)

/** Abgleich der Bestellung mit dem Auftrag: Eingetragen wird nur, was abweicht. Wer bestätigt, hält fest, dass der Rest entspricht. */
export function Abgleichkarte({ a, aendern, preise, sperre, vorwahl, onFesthalten, onEntfernen }: {
  a: Auftrag
  aendern: boolean
  preise: boolean
  sperre: boolean
  /** Position, an der gerade „Weicht ab“ geklickt wurde; `folge` macht jeden Klick neu. */
  vorwahl: { position: number; folge: number } | null
  /** Liefert Feldfehler oder null, wenn es geklappt hat. */
  onFesthalten: (e: AbweichungEingabe) => Promise<Feldfehler | null>
  onEntfernen: (x: Abweichung) => void
}) {
  const positionen = a.positionen.filter((p) => p.art !== 'Text')
  const [offen, setOffen] = useState(false)
  const [position, setPosition] = useState('')
  const [merkmal, setMerkmal] = useState<Abweichungsmerkmal | null>(null)
  const [laut, setLaut] = useState('')
  const [je, setJe] = useState('')
  const [grund, setGrund] = useState('')
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [gesehen, setGesehen] = useState(vorwahl)
  if (vorwahl !== gesehen) {
    setGesehen(vorwahl)
    if (vorwahl) { setOffen(true); setPosition(String(vorwahl.position)); setMerkmal(null); setLaut(''); setFehler({}) }
  }
  // Der Fokus holt das Feld auch ins Bild, wenn die Zeile weiter oben steht.
  useEffect(() => { if (vorwahl) document.getElementById('vo-abw-laut')?.focus() }, [vorwahl])
  const ort = position || String(positionen[0]?.nummer ?? NUR_KOPF)
  const p = positionen.find((x) => String(x.nummer) === ort)
  const zurWahl = merkmale(p, preise)
  const m = merkmal && zurWahl.includes(merkmal) ? merkmal : (zurWahl[0] ?? 'Sonstiges')
  const alsZahl = m === 'Preis' || m === 'Menge'
  const einheit = String(p?.preiseinheit ?? 1)
  const unser = !p ? (m === 'Zahlungsbedingung' ? a.zahlungsbedingung : m === 'Lieferbedingung' ? a.lieferbedingung : null)
    : m === 'Preis' ? (p.preis == null ? null : `${formatNumber(p.preis)} ${a.waehrung} je ${ZAHLEN.format(p.preiseinheit ?? 1)}`) : m === 'Menge' ? `${feldwert(p.menge)} ${p.einheitText}` : m === 'Index' ? p.index : m === 'Zeichnung' ? p.zeichnungsnummer : m === 'Werkstoff' ? p.werkstoff : m === 'Oberflaeche' ? p.oberflaeche : null
  const halteFest = async (entscheidung: Abweichungsentscheidung) => {
    const zahl = alsZahl && laut.trim() ? parseNumber(laut) : null
    if (!laut.trim() || Number.isNaN(zahl)) { setFehler({ laut: laut.trim() ? zahlmeldung(laut, `„${laut.trim()}“ ist keine Zahl.`) : 'Bitte eintragen, was in der Bestellung steht.' }); document.getElementById('vo-abw-laut')?.focus(); return }
    const f = await onFesthalten({ position: p ? p.nummer : null, merkmal: m, laut: alsZahl ? null : laut.trim(), zahl, je: m === 'Preis' ? Number(je || einheit) : null, entscheidung, grund: grund.trim() || null })
    if (f) { setFehler({ laut: Object.values(f).join(' ') }); return }
    setOffen(false); setLaut(''); setGrund(''); setJe(''); setFehler({})
  }
  if (a.abweichungen.length === 0 && (a.status !== 'Erfasst' || !aendern)) return null
  const bearbeitbar = a.status === 'Erfasst' && aendern
  return (
    <Card title="Abgleich mit der Bestellung" id="card-vo-abgleich">
      {a.abweichungen.length === 0 ? <p>{a.abgleichVon ? `Verglichen von ${a.abgleichVon}${a.abgleichAm ? ` am ${formatTag(a.abgleichAm)}` : ''}: Die Bestellung entspricht dem Auftrag.` : 'Keine Abweichung eingetragen. Mit „Bestätigen“ halten Sie fest, dass die Bestellung dem Auftrag entspricht.'}</p> : (
        <div><div className="tw-tabelle-region">
          <table className="tw-table tw-vo-abgleich" aria-labelledby="card-vo-abgleich">
            <thead><tr><th scope="col" className="tw-end tw-vo-nr">Pos.</th><th scope="col">Merkmal</th><th scope="col">Laut Bestellung</th><th scope="col">Bei uns</th>{preise ? <th scope="col" className="tw-end tw-vo-unterschied">Unterschied</th> : null}<th scope="col">Entscheidung</th></tr></thead>
            <tbody>
              {a.abweichungen.map((x) => {
                const name = `${MERKMAL[x.merkmal]}${x.position === null ? '' : `, Position ${x.position}`}`
                const teil = positionen.find((p) => p.nummer === x.position)
                // Vom Zuordnen eines anderen Artikels: bleibt, bis der passende zugeordnet ist.
                const vomArtikel = Boolean(teil?.artikelgrund) && ((x.merkmal === 'Zeichnung' && x.lautBestellung === teil?.zeichnungsnummer) || (x.merkmal === 'Werkstoff' && x.lautBestellung === teil?.werkstoff))
                const ungeklaert = x.entscheidung === 'Offen' || x.entscheidung === 'Rueckfrage'
                return (
                  <tr key={x.id ?? `termin${x.position ?? ''}`}>
                    <td className="tw-end">{x.position ?? '–'}</td>
                    <td>{MERKMAL[x.merkmal]}</td>
                    <td className="tw-cell-wrap" data-tag={x.merkmal === 'Termin' || undefined}>{wert(x, true, a.waehrung)}</td>
                    <td className="tw-cell-wrap" data-tag={x.merkmal === 'Termin' || undefined}>{wert(x, false, a.waehrung)}</td>
                    {preise ? <td className="tw-end tw-nowrap">{x.betragsdifferenz == null ? '' : <>{vorzeichen(x.betragsdifferenz, `${formatNumber(x.betragsdifferenz)} ${a.waehrung}`)}{x.prozentDifferenz == null ? null : <span className="tw-caption tw-vo-wer">{vorzeichen(x.prozentDifferenz, `${formatNumber(x.prozentDifferenz)}\u00A0%`)}</span>}</>}</td> : null}
                    <td className="tw-cell-wrap">
                      <strong className={ungeklaert ? 'tw-vo-ungeklaert' : undefined}>{x.merkmal === 'Termin' ? 'steht in der Auftragsbestätigung' : ENTSCHEIDUNG[x.entscheidung]}</strong>
                      {x.von ? <span className="tw-caption tw-vo-wer">{`${x.von}${x.am ? `, ${formatTag(x.am)}` : ''}${x.abweichungsgrund ? `: ${x.abweichungsgrund}` : ''}`}</span> : null}
                      {bearbeitbar && x.id ? (
                        <span className="tw-vo-entscheiden">
                          {entscheidungen(x.merkmal).filter((e) => e !== x.entscheidung).map((e) => <button key={e} type="button" className="tw-link" disabled={sperre} aria-label={`${KNOPF[e] ?? e}: ${name}`} onClick={() => void onFesthalten({ position: x.position, merkmal: x.merkmal, entscheidung: e })}>{KNOPF[e]}</button>)}
                          {vomArtikel ? null : <button type="button" className="tw-link" disabled={sperre} aria-label={`Abweichung entfernen: ${name}`} onClick={() => onEntfernen(x)}>Entfernen</button>}
                        </span>
                      ) : null}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div></div>
      )}
      {!bearbeitbar ? null : !offen ? <p className="tw-vk-neu"><button type="button" className="tw-btn" onClick={() => setOffen(true)}>Abweichung eintragen</button></p> : (
        <div className="tw-form tw-vo-abweichung" role="group" aria-label="Abweichung eintragen">
          <div className="tw-form-grid tw-va-kopf">
            <Field id="vo-abw-position" label="Wo">
              <Auswahlliste id="vo-abw-position" value={ort} eintraege={[...positionen.map((x) => ({ wert: String(x.nummer), text: `Position ${x.nummer}` })), { wert: NUR_KOPF, text: 'Ganzer Auftrag' }]} onChange={(e) => { setPosition(e.target.value); setFehler({}) }} />
            </Field>
            <Field id="vo-abw-merkmal" label="Was">
              <Auswahlliste id="vo-abw-merkmal" value={m} eintraege={zurWahl.map((x) => ({ wert: x, text: MERKMAL[x] }))} onChange={(e) => { setMerkmal(e.target.value as Abweichungsmerkmal); setLaut(''); setFehler({}) }} />
            </Field>
            <Field id="vo-abw-laut" label="Laut Bestellung" required error={fehler.laut} hint={unser ? `Bei uns: ${unser}` : undefined}>
              <input id="vo-abw-laut" className="tw-input" autoFocus autoComplete="off" maxLength={500} inputMode={alsZahl ? 'decimal' : undefined} aria-required value={laut} onChange={(e) => { setLaut(e.target.value); setFehler({}) }} {...fieldAria('vo-abw-laut', fehler.laut, unser ?? undefined)} />
            </Field>
            {m === 'Preis' ? <Field id="vo-abw-je" label="je"><Auswahlliste id="vo-abw-je" value={je || einheit} eintraege={['1', '10', '100', '1000'].map((x) => ({ wert: x, text: ZAHLEN.format(Number(x)) }))} onChange={(e) => setJe(e.target.value)} /></Field> : null}
            <Field id="vo-abw-grund" label="Grund (nur intern)"><input id="vo-abw-grund" className="tw-input" autoComplete="off" maxLength={200} value={grund} onChange={(e) => setGrund(e.target.value)} /></Field>
          </div>
          <div className="tw-vo-knoepfe">
            {entscheidungen(m).map((e) => <button key={e} type="button" className="tw-btn" disabled={sperre} onClick={() => void halteFest(e)}>{KNOPF[e]}</button>)}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => { setOffen(false); setFehler({}) }}>Abbrechen</button>
          </div>
          <p className="tw-caption">{ANDERES_TEIL.includes(m) ? 'Andere Zeichnung oder anderes Material ist ein anderes Teil: nachfragen oder neu anbieten. ' : 'Übernehmen ändert den Auftrag. '}{m === 'Sonstiges' ? 'Steht nicht in der Auftragsbestätigung.' : '„Unser Wert bleibt“ steht als Abweichung in der Auftragsbestätigung.'}</p>
        </div>
      )}
    </Card>
  )
}
