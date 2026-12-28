import { useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import type { Materialbedarf, Materialpreis } from '../../lib/api'
import { formatDate } from '../../lib/datum'
import { formatCurrency, formatNumber, preiswert } from '../../lib/format'
import type { Feldfehler } from '../../lib/kalkulationFormular'
import { getTeile, type Massfeld, type Materialauswahl } from '../../lib/kalkulationsteil'
import {
  ausWerkstoff,
  EINHEIT_TEXT,
  istFlach,
  leereMatZeile,
  massText,
  MENGENEINHEITEN,
  preisWeichtAb,
  setzeEinheit,
  setzePreis,
  uebernimmPreis,
  ZUSCHNITTEINHEITEN,
  type MatZeile,
  type Rohteilvorschlag,
} from '../../lib/materialFormular'
import { werkstoffeZu } from '../../lib/material'
import { hrefFor } from '../../lib/router'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { Auswahlliste, type Auswahltreffer } from '../Auswahlliste'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'

const SPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Werkstoff', gedaempft: true }]
/** So lange sucht die Seite nach dem Verlassen des Felds noch den Artikel, bevor es „gibt es nicht“ heißt. */
const MELDEPAUSE_MS = 600
const NEBENFELDER = ['mass2', 'mass3', 'endstaerke', 'dichte', 'kg'] as const

/**
 * Materialpositionen: Zuschnitte aus Platte, Blech, Stange oder Rohr mit mehreren Teilen je Zuschnitt, dazu feste Mengen je Teil. Artikel
 * oder Werkstoff bringen Form, Dicke, Dichte und Materialpreis mit; Gewicht, ganze Zuschnitte und Kosten rechnet der Server. Kennt weder
 * Seite noch Laden: Zeilen und Bedarf kommen herein, Änderungen gehen über `aendern` hinaus.
 */
export function Materialkarte({ zeilen, aendern, onMaterial, auswahl, bedarf, rohteil, onRohteil, planbar, planbarNeu = false, onRohmass, losmenge = null, feldfehler, details, nurLesen, preise, materialpreise, vorgabe, zusatz, mitKaufteil = false }: {
  zeilen: readonly MatZeile[]
  aendern: (f: (zeilen: MatZeile[]) => MatZeile[]) => void
  /** Nummer eingegeben; die Seite sucht Artikel oder Werkstoff und füllt die Zeile. */
  onMaterial: (key: number, nummer: string) => void
  auswahl: Materialauswahl | null
  bedarf: readonly Materialbedarf[]
  /** Rohteil aus der Detailkalkulation, wenn es vom Material abweicht. */
  rohteil: Rohteilvorschlag | null
  onRohteil: () => void
  /** Zeilen, für die der Verschnittplan (KA31) ein Rohmaß finden kann: Platte aus Kunststoff. */
  planbar?: (z: MatZeile) => boolean
  /** Noch kein Zuschnitt da, das Teil ist aber aus Kunststoff. */
  planbarNeu?: boolean
  /** „Rohmaß finden“ für die Zeile, null = für eine neue. */
  onRohmass?: (key: number | null) => void
  /** Teile je Los heute; weicht ein übernommener Plan davon ab, steht es an der Zeile. */
  losmenge?: number | null
  feldfehler: Feldfehler
  details: boolean
  nurLesen: boolean
  /** Heutiger Preis je Zeile (`key`); fehlt die Zeile, ist nicht gefragt. */
  preise: Readonly<Record<number, Materialpreis | null>>
  /** Darf die Materialpreise sehen (Verweis auf VK16). */
  materialpreise: boolean
  /**
   * Schnellkalkulation: Solange nichts dasteht, nur der Knopf statt einer leeren Karte; eine neue Position beginnt mit dem Werkstoff des Artikels und der Form,
   * aus der man das Teil üblicherweise fertigt.
   */
  vorgabe?: { werkstoff: string | null; form: string | null }
  /** Weiterer Knopf neben „Material hinzufügen“ (Teil einer Baugruppe). */
  zusatz?: ReactNode
  /** Baugruppe: eigener Knopf für Kaufteile (Menge je Teil statt Zuschnitt). */
  mitKaufteil?: boolean
}) {
  const bereich = useRef<HTMLDivElement>(null)
  const knopf = useRef<HTMLButtonElement>(null)
  const ziel = useRef<{ key: number; spalte: string } | null>(null)
  const [offen, setOffen] = useState<Readonly<Record<number, boolean>>>({})
  const werkstoffe = auswahl?.werkstoffe ?? []
  const formen = auswahl?.formen ?? []
  const je = (einheit: string) => `€/${EINHEIT_TEXT[einheit] ?? einheit}`
  const veraltet = zeilen.flatMap((z) => { const p = preise[z.key]; return preisWeichtAb(z, p) ? [{ z, p }] : [] })
  // Steht da, solange es gilt, nicht nur im Augenblick des Einsetzens.
  const allgemeiner = details ? zeilen.flatMap((z) => { const p = preise[z.key]; return z.herkunft !== 'Manuell' && !z.beigestellt && p?.hinweis ? [{ z, hinweis: p.hinweis }] : [] }) : []
  const ohne = zeilen.flatMap((z) => { const p = preise[z.key]; return z.herkunft !== 'Manuell' && p?.meldung ? [{ z, meldung: p.meldung }] : [] })

  useLayoutEffect(() => {
    if (ziel.current === null || !bereich.current) return
    fokussiere(feldInZeile(bereich.current, String(ziel.current.key), ziel.current.spalte))
    ziel.current = null
  }, [zeilen])

  const aendere = (key: number, f: (z: MatZeile) => MatZeile) => aendern((alle) => alle.map((z) => (z.key === key ? f(z) : z)))
  const hinzu = () => {
    const w = zeilen.length === 0 ? werkstoffe.find((x) => x.nummer === vorgabe?.werkstoff) : undefined
    const leer = leereMatZeile()
    const neu = w ? ausWerkstoff({ ...leer, form: formen.some((f) => f.form === vorgabe?.form) ? (vorgabe?.form ?? leer.form) : leer.form }, w) : leer
    ziel.current = { key: neu.key, spalte: w ? 'laenge' : 'material' }
    aendern((alle) => [...alle, neu])
  }
  const kaufteilHinzu = () => {
    const neu: MatZeile = { ...leereMatZeile(), art: 'Menge', form: '', einheit: 'STK' }
    ziel.current = { key: neu.key, spalte: 'material' }
    aendern((alle) => [...alle, neu])
  }
  const entferne = (key: number) => {
    aendern((alle) => alle.filter((z) => z.key !== key))
    knopf.current?.focus()
  }
  const sucheMaterial = useMaterialsuche(werkstoffe)
  /** Eingabe, mit der das Feld verlassen wurde; die Meldung wartet, bis die Seite den Artikel gesucht hat. */
  const [verlassen, setVerlassen] = useState<Readonly<Record<number, string>>>({})
  /** Feld verlassen: Ein eindeutiger Kurzname („C45“) wird zum Werkstoff. Erst hier, sonst würde beim Tippen aus „C45“ auf dem Weg zu „C45E“ schon die Nummer. */
  const ordneZu = (z: MatZeile) => {
    if (z.quelle !== null || !z.material.trim()) return
    const [w, zweiter] = werkstoffeZu(werkstoffe, z.material)
    if (w && !zweiter) aendere(z.key, (x) => (x.quelle === null && x.material === z.material ? ausWerkstoff(x, w) : x))
    else window.setTimeout(() => setVerlassen((x) => ({ ...x, [z.key]: z.material })), MELDEPAUSE_MS)
  }
  const unbekannt = (z: MatZeile): string | undefined => {
    if (nurLesen || z.quelle !== null || !z.material.trim() || verlassen[z.key] !== z.material) return undefined
    const mehrere = werkstoffeZu(werkstoffe, z.material)
    return mehrere.length > 1 ? `„${z.material.trim()}“ passt zu mehreren Werkstoffen (${mehrere.map((w) => w.nummer).join(', ')}): einen davon wählen.`
      : `„${z.material.trim()}“ ist weder Artikel noch Werkstoff: aus der Liste wählen oder das Feld leeren.`
  }

  const onTaste = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.defaultPrevented || nurLesen) return
    const feld = e.target as HTMLElement
    const i = zeilen.findIndex((z) => String(z.key) === feld.closest<HTMLElement>('[data-zeile]')?.dataset.zeile)
    const richtung = i < 0 ? null : zeilenrichtung(e)
    if (richtung === null) return
    e.preventDefault()
    const naechste = zeilen[i + richtung]
    if (naechste) fokussiere(feldInZeile(e.currentTarget, String(naechste.key), feld.dataset.spalte ?? 'material'))
    else if (richtung === 1 && e.key === 'Enter') knopf.current?.focus()
  }

  const rohmassknopf = planbarNeu && onRohmass ? <button type="button" className="tw-btn" title="Verschnittplan: welche Platte, welches Rohmaß, wie viel Verschnitt" onClick={() => onRohmass(null)}>Rohmaß finden</button> : null
  const summe = details ? bedarf.reduce((n, b) => n + (b.kostenJeLos ?? 0), 0) : 0
  const spalten = 7 + (details ? 3 : 0) + (nurLesen ? 0 : 1)

  if (vorgabe && zeilen.length === 0 && !nurLesen && !rohteil) {
    const w = werkstoffe.find((x) => x.nummer === vorgabe.werkstoff)
    return (
      <div className="tw-form-row tw-material-leer">
        <button ref={knopf} type="button" className="tw-btn" onClick={hinzu}>Material hinzufügen</button>
        {rohmassknopf}
        {zusatz}
        <span className="tw-caption">{w ? `Zuschnitt aus ${w.bezeichnung} mit Gewicht und Materialpreis; sonst genügt der Betrag je Stück oben.` : 'Zuschnitt, Abschnitt oder Kaufteil mit Gewicht und Preis; sonst genügt der Betrag je Stück oben.'}</span>
      </div>
    )
  }
  return (
    <Card title="Material" id="card-material" className="tw-material" actions={materialpreise ? <a className="tw-link" href={hrefFor({ page: 'materialpreise' })}>Materialpreise</a> : null}>
      {veraltet.length > 0 ? (
        <MessageStrip tone="warning" title="Materialpreis hat sich geändert." actions={nurLesen ? undefined : (
          <button type="button" className="tw-btn" onClick={() => aendern((alle) => alle.map((z) => { const neu = veraltet.find((v) => v.z.key === z.key); return neu ? uebernimmPreis(z, neu.p) : z }))}>{veraltet.length === 1 ? 'Neuen Preis übernehmen' : 'Neue Preise übernehmen'}</button>
        )}>
          {veraltet.map(({ z, p }) => `${z.bezeichnung}: ${z.preis} → ${preiswert(p.preisEuro)} ${je(p.einheit)}`).join('; ')}
        </MessageStrip>
      ) : null}
      {allgemeiner.length > 0 ? (
        <MessageStrip tone="warning" title="Der genauere Materialpreis gilt hier nicht.">{allgemeiner.map(({ z, hinweis }) => `${z.bezeichnung}: ${hinweis}`).join(' ')}</MessageStrip>
      ) : null}
      {ohne.length > 0 ? (
        <MessageStrip tone="warning" title="Kein gültiger Materialpreis.">
          {ohne.map(({ z, meldung }) => `${z.bezeichnung}: ${meldung}${z.preis.trim() ? ' Gerechnet ist mit dem bisherigen Preis.' : ''}`).join(' ')}
          {' Preis eintragen oder unter „Materialpreise“ pflegen.'}
        </MessageStrip>
      ) : null}
      {zeilen.length > 0 ? (
        <div ref={bereich} className="tw-tabelle-region" onKeyDown={onTaste}>
          <table className="tw-table tw-table-form tw-ag-tabelle tw-mat-tabelle" aria-labelledby="card-material">
            <colgroup>
              <col className="tw-mat-nr" />
              <col />
              <col className="tw-ag-zeit" />
              <col className="tw-ag-zeit" />
              <col className="tw-ag-zeit" />
              <col className="tw-ag-zeit" />
              <col className="tw-ag-zeit" />
              {details ? <><col className="tw-mat-preis" /><col className="tw-mat-einheit" /><col className="tw-ag-kosten" /></> : null}
              {nurLesen ? null : <col className="tw-ag-weg" />}
            </colgroup>
            <thead>
              <tr>
                <th scope="col">Artikel, Werkstoff</th>
                <th scope="col">Material</th>
                <th scope="col" className="tw-end tw-th-eingabe">L mm</th>
                <th scope="col" className="tw-end tw-th-eingabe">B mm</th>
                <th scope="col" className="tw-end tw-th-eingabe">Dicke, Ø</th>
                <th scope="col" className="tw-end tw-th-eingabe" title="Fertige Teile aus einem Zuschnitt">Teile je Z.</th>
                <th scope="col" className="tw-end tw-th-eingabe" title="Verschnitt in Prozent">Versch. %</th>
                {details ? (
                  <>
                    <th scope="col" className="tw-end tw-th-eingabe">Preis</th>
                    <th scope="col"><span className="tw-visually-hidden">Preis je</span></th>
                    <th scope="col" className="tw-end">Kosten €</th>
                  </>
                ) : null}
                {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
              </tr>
            </thead>
            <tbody>
              {zeilen.map((z, i) => (
                <Zeile key={z.key} z={z} nr={i + 1} {...{ formen, details, nurLesen, spalten, sucheMaterial }} bedarf={bedarf[i]} heute={preise[z.key]}
                  offen={offen[z.key] ?? NEBENFELDER.some((f) => feldfehler[`mat-${z.key}-${f}`])}
                  onOffen={(o) => setOffen((x) => ({ ...x, [z.key]: o }))}
                  fehler={(f) => (feldfehler[`mat-${z.key}-${f}`] ? true : undefined)}
                  onMaterial={(t) => onMaterial(z.key, t)}
                  onVerlassen={() => ordneZu(z)}
                  unbekannt={unbekannt(z)}
                  aendere={(f) => aendere(z.key, f)}
                  onRohmass={!nurLesen && onRohmass && planbar?.(z) ? () => onRohmass(z.key) : undefined}
                  losmenge={losmenge}
                  onEntfernen={() => entferne(z.key)} />
              ))}
            </tbody>
            {details && zeilen.length > 1 ? (
              <tfoot><tr><td colSpan={9}>Material gesamt</td><td className="tw-end">{formatNumber(summe)}</td>{nurLesen ? null : <td />}</tr></tfoot>
            ) : null}
          </table>
        </div>
      ) : nurLesen ? <p className="tw-muted">Keine Materialposition; gerechnet wird mit dem pauschalen Betrag im Kopf.</p> : null}
      {nurLesen ? null : (
        <div className="tw-card-note tw-ag-fuss">
          <button ref={knopf} type="button" className="tw-btn" onClick={hinzu}>Material hinzufügen</button>
          {rohmassknopf}
          {mitKaufteil ? <button type="button" className="tw-btn" onClick={kaufteilHinzu}>Kaufteil hinzufügen</button> : null}
          {zusatz}
          {rohteil ? <button type="button" className="tw-btn" onClick={onRohteil}>{`Rohteil aus Detail ${rohteil.ag} übernehmen: ${rohteil.text}`}</button> : null}
          {zeilen.length === 0 && !rohteil ? <p className="tw-caption">Zuschnitt, Abschnitt oder Kaufteil mit Gewicht und Preis; sonst genügt der Betrag je Stück im Kopf.</p> : null}
        </div>
      )}
    </Card>
  )
}

/** Artikel (ohne die kalkulierbaren Zeichnungsteile) vom Server und darunter die Werkstoffe als eigene Gruppe; bleibt über Zeichnungen stabil. */
function useMaterialsuche(werkstoffe: Materialauswahl['werkstoffe']) {
  const stoffe = useRef(werkstoffe)
  useLayoutEffect(() => { stoffe.current = werkstoffe }, [werkstoffe])
  const [suche] = useState(() => async (text: string, signal: AbortSignal): Promise<Auswahltreffer> => {
    const teile = (await getTeile(text, signal)).filter((t) => !t.zeichnungsteil).slice(0, 20)
    const worte = text.toLowerCase().split(/\s+/).filter(Boolean)
    // Wer genau den Werkstoff nennt („C45“), meint ihn und nicht den ersten Artikel daraus: Er steht vorn und wird mit Enter oder Tab übernommen.
    const genau = werkstoffeZu(stoffe.current, text)
    const passend = stoffe.current.filter((w) => !genau.includes(w) && worte.every((x) => `${w.nummer} ${w.bezeichnung} ${w.kurzname ?? ''}`.toLowerCase().includes(x)))
    const eintrag = (w: Materialauswahl['werkstoffe'][number]) => ({ wert: w.nummer, text: w.nummer, gruppe: 'Werkstoff', zellen: [w.nummer, w.bezeichnung, `${formatNumber(w.dichteGcm3)} g/cm³`] })
    return { eintraege: [...genau.map(eintrag), ...teile.map((t) => ({ wert: t.nummer, text: t.nummer, gruppe: 'Artikel', zellen: [t.nummer, t.bezeichnung, t.werkstoffbezeichnung ?? '–'] })), ...passend.map(eintrag)], treffer: genau.length + teile.length + passend.length }
  })
  return suche
}

/** Herkunft und Stichtag, z. B. „Materialpreis PE1000 ab 23.12.2026, Stichtag 24.12.2026“. */
const preisquelle = (z: MatZeile) =>
  [z.nachweis || (z.herkunft === 'Richtpreis' ? `Richtpreis${z.stand ? ` vom ${formatDate(z.stand)}` : ''}` : z.preis ? 'Materialpreis' : ''), z.stichtag ? `Stichtag ${formatDate(z.stichtag)}` : ''].filter(Boolean).join(', ') || null

function Zeile({ z, nr, formen, bedarf: b, heute, details, nurLesen, spalten, offen, onOffen, fehler, sucheMaterial, onMaterial, onVerlassen, unbekannt, aendere, onRohmass, losmenge, onEntfernen }: {
  z: MatZeile
  nr: number
  formen: Materialauswahl['formen']
  bedarf?: Materialbedarf
  heute?: Materialpreis | null
  details: boolean
  nurLesen: boolean
  spalten: number
  offen: boolean
  onOffen: (offen: boolean) => void
  fehler: (feld: string) => true | undefined
  sucheMaterial: (s: string, signal: AbortSignal) => Promise<Auswahltreffer>
  onMaterial: (nummer: string) => void
  onVerlassen: () => void
  /** Warum die Eingabe zu nichts gehört. */
  unbekannt?: string
  aendere: (f: (z: MatZeile) => MatZeile) => void
  onRohmass?: () => void
  losmenge: number | null
  onEntfernen: () => void
}) {
  const zuschnitt = z.art === 'Zuschnitt'
  const masse = formen.find((f) => f.form === z.form)?.masse ?? []
  const titel = (feld: Massfeld, sonst: string) => masse.find((m) => m.feld === feld)?.bezeichnung ?? sonst
  const eingabe = (name: string, wert: string, label: string, setze: (t: string) => (x: MatZeile) => MatZeile, disabled = false) => (
    <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte={name} aria-label={`${label}, Material ${nr}`} title={label} value={wert} disabled={disabled} aria-invalid={fehler(name)}
      onChange={(e) => aendere(setze(e.target.value))} />
  )
  const mass = (feld: Massfeld, sonst: string) => eingabe(feld, z.masse[feld], titel(feld, sonst), (t) => (x) => ({ ...x, masse: { ...x.masse, [feld]: t } }))
  const neben = (name: string, text: string, einheit: string, feld: ReactNode) => <label key={name} className="tw-subfield">{text}{feld}{einheit}</label>
  const hat = (feld: Massfeld) => masse.some((m) => m.feld === feld)
  return (
    <>
      <tr data-zeile={z.key} className="tw-row-main">
        <td onBlur={onVerlassen}>
          <Auswahlliste zelle freitext className="tw-auswahl-mono" data-spalte="material" aria-label={`Artikel oder Werkstoff, Material ${nr}`} placeholder="Suche" keineTreffer="Weder Artikel noch Werkstoff gefunden." maxLength={40}
            value={z.material} onChange={(e) => onMaterial(e.target.value)} spalten={SPALTEN} lade={sucheMaterial} aria-invalid={fehler('material') ?? (unbekannt ? true : undefined)} aria-describedby={unbekannt ? `mat-${z.key}-unbekannt` : undefined} />
        </td>
        <td>
          <span className="tw-wachsend" data-text={z.bezeichnung}>
            <textarea className="tw-input-cell" rows={1} data-spalte="name" aria-label={`Bezeichnung, Material ${nr}`} value={z.bezeichnung} maxLength={200}
              onChange={(e) => { const t = e.target.value.replace(/\s*[\r\n]+\s*/g, ' '); aendere((x) => ({ ...x, bezeichnung: t })) }} />
          </span>
        </td>
        {zuschnitt ? (
          <>
            <td>{z.form ? mass('laenge', 'Länge') : null}</td>
            <td>{hat('breite') ? mass('breite', 'Breite') : null}</td>
            <td>{z.form ? mass('mass1', 'Dicke') : null}</td>
            <td>{eingabe('teile', z.teile, 'Teile je Zuschnitt', (t) => (x) => ({ ...x, teile: t }))}</td>
          </>
        ) : (
          <>
            <td colSpan={3} className="tw-end tw-muted">{`Menge je Teil in ${EINHEIT_TEXT[z.einheit] ?? z.einheit}`}</td>
            <td>{eingabe('menge', z.menge, 'Menge je Teil', (t) => (x) => ({ ...x, menge: t }))}</td>
          </>
        )}
        <td>{eingabe('verschnitt', z.verschnitt, 'Verschnitt in Prozent', (t) => (x) => ({ ...x, verschnitt: t }))}</td>
        {details ? (
          <>
            <td>{eingabe('preis', z.beigestellt ? '' : z.preis, 'Preis', (t) => (x) => setzePreis(x, t), z.beigestellt)}</td>
            <td><Auswahlliste zelle aria-label={`Preis je, Material ${nr}`} value={z.einheit} onChange={(e) => { const einheit = e.target.value; aendere((x) => setzeEinheit(x, einheit)) }} eintraege={zuschnitt ? ZUSCHNITTEINHEITEN : MENGENEINHEITEN} /></td>
            <td className="tw-end">{b?.kostenJeLos === undefined ? '–' : formatNumber(b.kostenJeLos)}</td>
          </>
        ) : null}
        {nurLesen ? null : <td><button type="button" tabIndex={-1} className="tw-btn tw-btn-transparent" title="Entfernen" aria-label={`Material ${nr} entfernen`} onClick={onEntfernen}>×</button></td>}
      </tr>
      <tr data-zeile={z.key} className="tw-row-sub">
        <td colSpan={spalten}>
          {unbekannt ? <p id={`mat-${z.key}-unbekannt`} role="status" className="tw-msg tw-msg-error tw-cell-wrap">{unbekannt}</p> : null}
          <p className="tw-caption tw-cell-wrap" aria-label={`Bedarf, Material ${nr}`}>
            {[
              zuschnitt && z.form ? `${formen.find((f) => f.form === z.form)?.bezeichnung ?? z.form} ${massText(z)}` : null,
              z.endstaerke.trim() && z.endstaerke !== z.masse.mass1 ? `gehobelt auf ${z.endstaerke} mm${b?.abtragMm ? ` (Abtrag ${formatNumber(b.abtragMm, 1)} mm)` : ''}` : null,
              b?.zuschnitte != null ? `${formatNumber(b.zuschnitte, 0)} ${b.zuschnitte === 1 ? 'Zuschnitt' : 'Zuschnitte'}${b.freiePlaetze ? `, ${b.freiePlaetze} Plätze frei` : ''}` : null,
              b?.einsatzKg != null ? `${formatNumber(b.einsatzKg, 3)} kg` : null,
              z.plan ? `Rohmaß und Verschnitt aus ${z.plan}` : null,
              z.beigestellt ? 'beigestellt' : details && z.herkunft !== 'Manuell' ? preisquelle(z) : details && z.stand ? `Preis von Hand vom ${formatDate(z.stand)}` : null,
            ].filter(Boolean).join(' · ') || (zuschnitt ? 'Artikel oder Werkstoff wählen, dann das Zuschnittmaß.' : z.bezeichnung.trim() ? '' : 'Artikel wählen oder Bezeichnung eintragen, dann Menge und Preis.')}
            {!nurLesen && z.plan && z.planmenge !== null && losmenge !== null && losmenge !== z.planmenge ? <strong>{` · Der Plan galt für ${formatNumber(z.planmenge, 0)} Teile, jetzt sind es ${formatNumber(losmenge, 0)}: Rohmaß neu finden.`}</strong> : null}
            {' '}
            {onRohmass ? <><button type="button" className="tw-link" title="Verschnittplan: welche Platte, welches Rohmaß, wie viel Verschnitt" onClick={onRohmass}>Rohmaß finden<span className="tw-visually-hidden">{` für Material ${nr}`}</span></button>{' · '}</> : null}
            {!nurLesen && details && z.herkunft === 'Manuell' && !z.preis.trim() && heute?.preisEuro != null ? <><button type="button" className="tw-link" onClick={() => aendere((x) => uebernimmPreis(x, heute))}>{`${preiswert(heute.preisEuro)} €/${EINHEIT_TEXT[heute.einheit] ?? heute.einheit} übernehmen`}</button>{' '}</> : null}
            <button type="button" className="tw-link" aria-expanded={offen} onClick={() => onOffen(!offen)}>{offen ? 'weniger' : 'mehr'}<span className="tw-visually-hidden">{` Angaben zu Material ${nr}`}</span></button>
          </p>
          {offen ? (
            <div className="tw-subfields">
              <span className="tw-subfield">Art
                <Auswahlliste zelle className="tw-auswahl-m" aria-label={`Art, Material ${nr}`} value={zuschnitt ? z.form : 'Menge'} onChange={(e) => { const w = e.target.value; aendere((x) => (w === 'Menge' ? setzeEinheit({ ...x, art: 'Menge', form: '', endstaerke: '' }, 'STK') : x.art === 'Menge' ? setzeEinheit({ ...x, art: 'Zuschnitt', form: w, endstaerke: '' }, 'KG') : { ...x, form: w, endstaerke: '' })) }}
                  eintraege={[...formen.map((f) => ({ wert: f.form, text: f.bezeichnung })), { wert: '', text: 'Zuschnitt, Gewicht von Hand' }, { wert: 'Menge', text: 'Menge je Teil' }]} />
              </span>
              {hat('mass2') ? neben('mass2', titel('mass2', 'Maß 2'), 'mm', mass('mass2', 'Maß 2')) : null}
              {hat('mass3') ? neben('mass3', titel('mass3', 'Maß 3'), 'mm', mass('mass3', 'Maß 3')) : null}
              {istFlach(z) ? neben('endstaerke', 'Endstärke', 'mm', eingabe('endstaerke', z.endstaerke, 'Endstärke nach dem Hobeln', (t) => (x) => ({ ...x, endstaerke: t }))) : null}
              {zuschnitt && z.form ? neben('dichte', 'Dichte', 'g/cm³', eingabe('dichte', z.dichte, 'Dichte', (t) => (x) => ({ ...x, dichte: t }))) : null}
              {zuschnitt && !z.form ? neben('kg', 'Gewicht je Zuschnitt', 'kg', eingabe('kg', z.kg, 'Gewicht je Zuschnitt', (t) => (x) => ({ ...x, kg: t }))) : null}
              <label className="tw-check tw-caption"><input type="checkbox" checked={z.beigestellt} onChange={(e) => { const an = e.target.checked; aendere((x) => ({ ...x, beigestellt: an })) }} />vom Kunden beigestellt</label>
              {details && b?.kostenweg ? <span className="tw-subfield tw-cell-wrap">{`${b.kostenweg} = ${formatCurrency(b.kostenJeLos ?? 0)}`}</span> : null}
            </div>
          ) : null}
        </td>
      </tr>
    </>
  )
}
