import type { Abrechnungsbasis, Arbeitsgang, ArbeitsplatzAuswahl, Zeitbezug } from '../../lib/api'
import { formatNumber } from '../../lib/format'
import {
  BASIS_TEXT,
  laufsatz,
  mitEnergie,
  setzeSatz,
  setzeZeit,
  uebernimmStammsatz,
  waehleArbeitsplatz,
  ZEITBEZUG_TEXT,
  type AgHinweis,
  type AgZeile,
  type FremdFormular,
  type SatzFeld,
  type Stamm,
} from '../../lib/kalkulationFormular'
import { Anzeigeknopf } from '../Anzeigeknopf'
import { Auswahlliste } from '../Auswahlliste'
import { StatusBadge } from '../StatusBadge'

const BASEN: readonly Abrechnungsbasis[] = ['JeStueck', 'JeKg', 'JeM2', 'Pauschal']
/** Felder unter der Zeile: ein Fehler darin klappt sie auf. */
export const NEBENFELDER = ['bed', 'rl', 'eb', 'es', 'verbrauch', 'jeAufspannung', 'transport', 'lieferzeit'] as const

/** Auswahlliste der Arbeitsplätze: Nummer, Bezeichnung, Technologie; der Satz (Maschine + Lohn) nur, wenn der Server ihn mitschickt. */
export function arbeitsplatzwahl(auswahl: readonly ArbeitsplatzAuswahl[]) {
  const mitSatz = auswahl.some((a) => a.maschinenstundensatzEuro !== undefined)
  return {
    spalten: [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Technologie', gedaempft: true }, ...(mitSatz ? [{ kopf: 'Satz €/h', ende: true }] : [])],
    eintraege: auswahl.map((a) => ({
      wert: a.nummer,
      text: a.nummer,
      suche: a.gruppe,
      zellen: [a.nummer, a.bezeichnung, a.technologien.length > 0 ? a.technologien.map((t) => t.bezeichnung).join(', ') : 'fehlt', ...(mitSatz ? [formatNumber((a.maschinenstundensatzEuro ?? 0) + (a.lohnstundensatzEuro ?? 0))] : [])],
    })),
  }
}

interface Eigenschaften {
  z: AgZeile
  index: number
  hinweis: AgHinweis
  /** Abweichende Nebenwerte als Text; stehen auch bei zugeklappter Zeile da. */
  abweichend: string[]
  hatNebenwerte: boolean
  offen: boolean
  /** Ergebnis des Arbeitsgangs; Kosten fehlen ohne Recht. */
  k?: Arbeitsgang
  stamm: Stamm
  platzwahl: ReturnType<typeof arbeitsplatzwahl>
  details: boolean
  nurLesen: boolean
  mitKlappe: boolean
  mitDetail: boolean
  spalten: number
  fehler: (feld: string) => true | undefined
  aendere: (f: (z: AgZeile) => AgZeile) => void
  onKlappe: (offen: boolean) => void
  onFokus: () => void
  onDetail: () => void
  onEntfernen: () => void
  /** −1 nach oben, +1 nach unten; null am Rand. */
  onVerschieben: Readonly<Record<'hoch' | 'runter', (() => void) | null>>
}

/** Eine Zeile der Arbeitsgänge samt aufklappbaren Nebenwerten. data-zeile/data-spalte steuern die Pfeiltasten (lib/tabellentasten). */
export function Arbeitsgangzeile(p: Eigenschaften) {
  const { z, index, offen, abweichend, hinweis, k, details, nurLesen, mitKlappe, mitDetail, spalten, fehler, aendere } = p
  const nr = z.nummer
  const zahl = (feld: 'tr' | 'te' | 'ms' | 'ls', name: string, setze: (x: AgZeile, text: string) => AgZeile) => (
    <td>
      <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte={feld} aria-label={`${name} ${nr}`} value={z[feld]} aria-invalid={fehler(feld)}
        onChange={(e) => { const t = e.target.value; aendere((x) => setze(x, t)) }} />
    </td>
  )
  const lauf = z.ms.trim() ? laufsatz(z) : Number.NaN
  const nebenzeile = offen || abweichend.length > 0

  return (
    <>
      <tr data-zeile={z.key} data-fremd={z.fremd ? 'true' : undefined} className={nebenzeile ? 'tw-row-main' : undefined} onFocusCapture={p.onFokus}>
        {mitKlappe ? (
          <td className="tw-ag-klappzelle">
            {p.hatNebenwerte ? (
              <Anzeigeknopf nurLesen={nurLesen} ohneTab className="tw-klappknopf" title={nurLesen ? 'Nebenwerte' : 'Nebenwerte (F2)'} label={`Nebenwerte ${nr}`} offen={offen} onKlick={() => p.onKlappe(!offen)}>
                <span aria-hidden="true">{offen ? '▾' : '▸'}</span>
              </Anzeigeknopf>
            ) : null}
          </td>
        ) : null}
        <td>
          <input className="tw-input-cell tw-mono" data-spalte="nr" aria-label={`AG-Nummer Zeile ${index + 1}`} value={z.nummer} maxLength={20} autoComplete="off" aria-invalid={fehler('nummer')}
            onChange={(e) => { const t = e.target.value; aendere((x) => ({ ...x, nummer: t })) }} />
        </td>
        {z.fremd ? <td><StatusBadge tone="neutral">Fremd</StatusBadge></td> : (
          <td>
            <Auswahlliste zelle freitext className="tw-auswahl-key" data-spalte="platz" aria-label={`Arbeitsplatz ${nr}`} placeholder="Suche" keineTreffer="Kein Arbeitsplatz gefunden." value={z.arbeitsplatz} maxLength={20}
              onChange={(e) => aendere((x) => waehleArbeitsplatz(x, e.target.value, p.stamm))} spalten={p.platzwahl.spalten} eintraege={p.platzwahl.eintraege} />
            {hinweis.art === 'gesperrt' ? <p className="tw-caption tw-msg-error">gesperrt</p> : hinweis.art === 'unbekannt' ? <p className="tw-caption tw-msg-error tw-cell-wrap">nicht im Stamm</p> : null}
          </td>
        )}
        <td>
          {/* Wächst mit dem Text: eine Zeile, bei langen Bezeichnungen so viele wie nötig – nie abgeschnitten. */}
          <span className="tw-wachsend" data-text={z.bezeichnung}>
            <textarea className="tw-input-cell" rows={1} data-spalte={z.fremd ? 'name platz' : 'name'} aria-label={`Bezeichnung ${nr}`} value={z.bezeichnung} maxLength={200} aria-invalid={fehler('bezeichnung')}
              onFocus={(e) => e.target.select()}
              onChange={(e) => { const t = e.target.value.replace(/\s*[\r\n]+\s*/g, ' '); aendere((x) => ({ ...x, bezeichnung: t })) }} />
          </span>
        </td>
        {z.fremd ? <Fremdpreis {...p} fr={z.fremd} /> : (
          <>
            {zahl('tr', 'Rüstzeit', (x, t) => setzeZeit(x, 'tr', t))}
            {zahl('te', 'Stückzeit', (x, t) => setzeZeit(x, 'te', t))}
            {details ? (
              <>
                {zahl('ms', 'Maschinensatz', (x, t) => setzeSatz(x, 'ms', t, p.stamm))}
                {zahl('ls', 'Lohnsatz', (x, t) => setzeSatz(x, 'ls', t, p.stamm))}
                <td className="tw-end tw-muted">{Number.isNaN(lauf) ? '–' : formatNumber(lauf)}</td>
                <td className="tw-end">{k?.ruestkosten === undefined ? '–' : formatNumber(k.ruestkosten)}</td>
                <td className="tw-end">{k?.laufkosten === undefined ? '–' : formatNumber(k.laufkosten + (k.verbrauchskosten ?? 0))}</td>
              </>
            ) : null}
          </>
        )}
        {mitDetail ? (
          <td>
            {z.fremd || (nurLesen && !z.detail) ? null : (
              <Anzeigeknopf nurLesen={nurLesen} ohneTab className={z.detail ? 'tw-btn tw-btn-detail-on' : 'tw-btn tw-btn-transparent'} onKlick={p.onDetail}
                title={z.detail ? `Detailkalkulation (F6), ${z.zeitenUebersteuert ? 'Zeiten danach von Hand geändert' : 'tr und te aus dem Detail'}` : 'Detailkalkulation (F6)'}>
                {z.detail && !z.zeitenUebersteuert ? <span aria-hidden="true">✓</span> : null}
                Detail<span className="tw-visually-hidden">{` Arbeitsgang ${nr}`}</span>
              </Anzeigeknopf>
            )}
          </td>
        ) : null}
        {nurLesen ? null : (
          <td>
            <button type="button" tabIndex={-1} className="tw-btn tw-btn-transparent" title="Entfernen (Strg+Entf)" aria-label={`Arbeitsgang ${nr} entfernen`} onClick={p.onEntfernen}>×</button>
          </td>
        )}
      </tr>
      {nebenzeile ? (
        // Wer hier arbeitet, will die Felder behalten, auch wenn ein Wert wieder dem Standard entspricht.
        <tr data-zeile={z.key} className="tw-row-sub" onFocusCapture={() => { p.onFokus(); p.onKlappe(true) }}>
          {mitKlappe ? <td /> : null}
          <td colSpan={spalten - (mitKlappe ? 1 : 0)}>
            {!offen ? <p className="tw-caption tw-cell-wrap">{abweichend.join(' · ')}</p> : z.fremd ? <Fremdnebenwerte {...p} fr={z.fremd} /> : <Nebenwerte {...p} />}
          </td>
        </tr>
      ) : null}
    </>
  )
}

/** Beschriftetes Feld in der aufgeklappten Zeile. */
function Nebenfeld({ name, einheit, title, spalte, label, wert, platzhalter, invalid, onChange }: {
  name: string
  einheit?: string
  title?: string
  spalte: string
  label: string
  wert: string
  platzhalter?: string
  invalid?: true
  onChange: (text: string) => void
}) {
  return (
    <label className="tw-subfield" title={title}>
      {name}
      <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" autoComplete="off" data-spalte={spalte} aria-label={label} placeholder={platzhalter} value={wert} aria-invalid={invalid} onChange={(e) => onChange(e.target.value)} />
      {einheit}
    </label>
  )
}

const BEZUEGE: readonly Zeitbezug[] = ['JeTeil', 'JeZuschnitt', 'JeAufspannung']
const HERKUNFT_TEXT = { uebersteuert: 'übersteuert', ungeteilt: 'ungeteilt (Altbestand)', abweichung: 'Stamm geändert' } as const

/** Verschieben mit der Maus; mit der Tastatur Strg+↑/↓. */
function Verschieben({ z, nurLesen, onVerschieben: v }: Eigenschaften) {
  if (nurLesen) return null
  return (
    <span className="tw-subfield">
      Reihenfolge
      <button type="button" className="tw-btn tw-btn-transparent" title="nach oben (Strg+↑)" aria-label={`Arbeitsgang ${z.nummer} nach oben`} disabled={!v.hoch} onClick={() => v.hoch?.()}>↑</button>
      <button type="button" className="tw-btn tw-btn-transparent" title="nach unten (Strg+↓)" aria-label={`Arbeitsgang ${z.nummer} nach unten`} disabled={!v.runter} onClick={() => v.runter?.()}>↓</button>
    </span>
  )
}

function Nebenwerte(p: Eigenschaften) {
  const { z, hinweis: h, stamm, nurLesen, fehler, aendere } = p
  const satz = (feld: SatzFeld) => (text: string) => aendere((x) => setzeSatz(x, feld, text, stamm))
  return (
    <div className="tw-subfields">
      <Nebenfeld name="Bedienanteil" title="1 = eine Person je Maschine, 0,5 = eine Person für zwei" spalte="bed" label={`Bedienanteil ${z.nummer}`} wert={z.bed} invalid={fehler('bed')} onChange={(t) => aendere((x) => ({ ...x, bed: t }))} />
      <Nebenfeld name="Rüstlohn" einheit="€/h" spalte="rl" label={`Rüstlohnsatz ${z.nummer}`} platzhalter="wie Lohn" wert={z.rl} invalid={fehler('rl')} onChange={satz('rl')} />
      {mitEnergie(z, stamm) ? (
        <>
          <Nebenfeld name="Energie Betrieb" einheit="€/h" spalte="eb" label={`Energie Betrieb ${z.nummer}`} wert={z.eb} invalid={fehler('eb')} onChange={satz('eb')} />
          <Nebenfeld name="Bereitschaft" einheit="€/h" spalte="es" label={`Energie Bereitschaft ${z.nummer}`} wert={z.es} invalid={fehler('es')} onChange={satz('es')} />
        </>
      ) : null}
      <Nebenfeld name="Verbrauch" einheit="€ je Stk" spalte="verbrauch" label={`Verbrauch je Stück ${z.nummer}`} wert={z.verbrauch} invalid={fehler('verbrauch')} onChange={(t) => aendere((x) => ({ ...x, verbrauch: t }))} />
      {/* Kein label um die Auswahlliste: ein Klick auf einen Eintrag öffnete sie gleich wieder. */}
      <span className="tw-subfield" title="Sägen und Hobeln zählen je Zuschnitt, Fräsen oft je Aufspannung">
        te gilt
        <Auswahlliste zelle aria-label={`Zeitbezug ${z.nummer}`} value={z.zeitbezug} onChange={(e) => { const b = e.target.value as Zeitbezug; aendere((x) => ({ ...x, zeitbezug: b })) }} eintraege={BEZUEGE.map((b) => ({ wert: b, text: ZEITBEZUG_TEXT[b] }))} />
      </span>
      {z.zeitbezug === 'JeAufspannung' ? <Nebenfeld name="Teile je Aufspannung" einheit="Stk" spalte="jeAufspannung" label={`Teile je Aufspannung ${z.nummer}`} wert={z.jeAufspannung} invalid={fehler('jeAufspannung')} onChange={(t) => aendere((x) => ({ ...x, jeAufspannung: t }))} /> : null}
      <Verschieben {...p} />
      {h.art === 'uebersteuert' || h.art === 'abweichung' || h.art === 'ungeteilt' ? (
        <span className="tw-subfield">
          {`${HERKUNFT_TEXT[h.art]}, Stamm Maschine ${formatNumber(h.stamm.ms)} / Lohn ${formatNumber(h.stamm.ls)} €/h`}
          {h.stamm.energieGetrennt ? `, Energie ${formatNumber(h.stamm.eb)} / ${formatNumber(h.stamm.es)} €/h` : ''}
          {nurLesen ? null : <button type="button" className="tw-link" aria-label={`Stammsätze ${z.nummer} übernehmen`} onClick={() => aendere((x) => uebernimmStammsatz(x, stamm))}>übernehmen</button>}
        </span>
      ) : null}
      {z.detail && z.zeitenUebersteuert ? <span className="tw-subfield">tr/te von Hand, nicht aus dem Detail</span> : null}
    </div>
  )
}

type Fremdangaben = Eigenschaften & { fr: FremdFormular }
const setzeFremd = (aendere: Eigenschaften['aendere'], feld: keyof FremdFormular) => (wert: string) =>
  aendere((x) => (x.fremd ? { ...x, fremd: { ...x.fremd, [feld]: wert } } : x))

/** Fremdarbeitsgang: Preis, Abrechnung und Mindestpreis über den Spalten der Zeiten und Sätze, Kosten unter Rüsten/Laufen. */
function Fremdpreis({ z, fr, k, details, fehler, aendere }: Fremdangaben) {
  const abrechnung = (
    <Auswahlliste zelle aria-label={`Abrechnung ${z.nummer}`} value={fr.basis} onChange={(e) => setzeFremd(aendere, 'basis')(e.target.value)} eintraege={BASEN.map((b) => ({ wert: b, text: BASIS_TEXT[b] }))} />
  )
  if (!details) return <td colSpan={2}>{abrechnung}</td>
  return (
    <>
      <td colSpan={5}>
        <div className="tw-ag-fremdpreis">
          <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="preis tr te ms" placeholder="Preis" title={`Preis in € ${BASIS_TEXT[fr.basis]}`} aria-label={`Preis ${z.nummer} ${BASIS_TEXT[fr.basis]}`} value={fr.preis} aria-invalid={fehler('preis')} onChange={(e) => setzeFremd(aendere, 'preis')(e.target.value)} />
          <span className="tw-caption" aria-hidden="true">€</span>
          {abrechnung}
          <span className="tw-caption" aria-hidden="true">mind.</span>
          <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="mindest ls" title="Mindestpreis in € je Los" aria-label={`Mindestpreis ${z.nummer}`} value={fr.mindest} aria-invalid={fehler('mindest')} onChange={(e) => setzeFremd(aendere, 'mindest')(e.target.value)} />
          <span className="tw-caption" aria-hidden="true">€</span>
        </div>
      </td>
      <td className="tw-end tw-cell-wrap" colSpan={2}>
        {k?.fremdkosten === undefined ? '–' : formatNumber(k.fremdkosten)}
        {k?.mindestpreisGreift ? <p className="tw-caption">Mindestpreis greift</p> : null}
      </td>
    </>
  )
}

function Fremdnebenwerte(p: Fremdangaben) {
  const { z, fr, k, details, fehler, aendere } = p
  return (
    <div className="tw-subfields">
      {details ? <Nebenfeld name="Transport" einheit="€ je Los" spalte="transport" label={`Transport ${z.nummer}`} wert={fr.transport} invalid={fehler('transport')} onChange={setzeFremd(aendere, 'transport')} /> : null}
      <Nebenfeld name="Lieferzeit" einheit="AT" spalte="lieferzeit" label={`Lieferzeit ${z.nummer}`} wert={fr.lieferzeit} invalid={fehler('lieferzeit')} onChange={setzeFremd(aendere, 'lieferzeit')} />
      <label className="tw-subfield">
        Lieferant
        <input className="tw-input-cell" data-spalte="lieferant" aria-label={`Lieferant ${z.nummer}`} maxLength={200} value={fr.lieferant} onChange={(e) => setzeFremd(aendere, 'lieferant')(e.target.value)} />
      </label>
      <Verschieben {...p} />
      {details && k?.kostenweg ? <span className="tw-subfield tw-cell-wrap">{k.kostenweg}</span> : null}
    </div>
  )
}
