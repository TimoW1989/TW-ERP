import { useEffect, useState } from 'react'
import type { Feldfehler, PositionFormular, Zuschnittmasse } from '../../lib/angebot'
import { sucheArtikelMitVorartikeln } from '../../lib/auswahlsuche'
import { findArtikel, getWerkstoffe, KANTENAUSFUEHRUNG, OBERFLAECHE, type Werkstoff } from '../../lib/material'
import { einheitenZu } from '../../lib/preise'
import { dickenvorgabe, useToleranzen } from '../../lib/toleranz'
import { Auswahlliste } from '../Auswahlliste'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const liste = (texte: Readonly<Record<string, string>>) => Object.entries(texte).map(([wert, text]) => ({ wert, text }))
const REZYKLAT = [{ wert: 'Neuware', text: 'Neuware' }, { wert: 'Rezyklat', text: 'Regenerat' }]
type Massfeld = { [K in keyof Zuschnittmasse]: Zuschnittmasse[K] extends number | null ? K : never }[keyof Zuschnittmasse]

/** Material, Maße und Ausführung eines Zuschnitts, in der Reihenfolge, in der sie am Telefon kommen. Was fehlt, sucht die Preisauskunft oder nennt der Hinweis vor dem Ausgeben. */
export function Zuschnittfelder({ p, name, ort, fehler, werkstoffe, onAendern }: {
  p: PositionFormular
  /** „Position 10“ für die Beschriftung. */
  name: string
  /** Pfad der Position in den Feldfehlern. */
  ort: string
  fehler: Feldfehler
  werkstoffe: readonly Werkstoff[]
  onAendern: (teil: Partial<PositionFormular>) => void
}) {
  const vorgaben = useToleranzen()
  const falsch = (feld: string) => (fehler[`${ort}.${feld}`] ? true : undefined)
  const offen = (nummer: string) => (werkstoffe.find((w) => w.nummer === nummer)?.sorten ?? []).filter((s) => !s.gesperrt || s.bezeichnung === p.sorte)
  const sorten = offen(p.werkstoff)
  const farben = sorten.find((s) => s.bezeichnung === p.sorte)?.farben ?? []
  const mass = (feld: Massfeld, label: string, hinweis?: string) => (
    <label className="tw-label">{label}
      <input className="tw-input-cell tw-input-end" inputMode={feld === 'dickentoleranzMm' ? 'text' : 'decimal'} autoComplete="off" maxLength={16} data-spalte={feld} aria-label={`${label}, ${name}`} placeholder={hinweis} aria-invalid={falsch(feld)} value={p[feld]} onChange={(e) => onAendern({ [feld]: e.target.value })} />
    </label>
  )
  // Kein label um die Auswahl: Ein Klick auf einen Eintrag ginge sonst noch einmal an das Feld und öffnete die Liste wieder.
  const wahl = (feld: 'sorte' | 'farbe' | 'rezyklat' | 'kante' | 'oberflaeche', label: string, eintraege: { wert: string; text: string }[], leer = 'ohne Angabe') => (
    <div className="tw-label">{label}
      <Auswahlliste zelle leer={leer} value={p[feld]} disabled={eintraege.length === 0} eintraege={eintraege} aria-label={`${label}, ${name}`} aria-invalid={falsch(feld)} onChange={(e) => onAendern(feld === 'sorte' ? { sorte: e.target.value, farbe: '' } : { [feld]: e.target.value })} />
    </div>
  )
  return (
    <>
      <div className="tw-label">Werkstoff
        <Auswahlliste zelle filter data-spalte="werkstoff" eintraege={werkstoffe.filter((w) => !w.gesperrt || w.nummer === p.werkstoff).map((w) => ({ wert: w.nummer, text: w.nummer, suche: `${w.bezeichnung} ${w.kurzname ?? ''}` }))} value={p.werkstoff} aria-label={`Werkstoff, ${name}`} aria-invalid={falsch('werkstoff')}
          onChange={(e) => { const neu = offen(e.target.value); onAendern({ werkstoff: e.target.value, sorte: neu.length === 1 ? (neu[0]?.bezeichnung ?? '') : '', farbe: '' }) }} />
      </div>
      {wahl('sorte', 'Sorte', sorten.map((s) => ({ wert: s.bezeichnung, text: s.bezeichnung })))}
      {mass('laengeMm', 'Länge (mm)')}
      {mass('breiteMm', 'Breite (mm)')}
      {mass('staerkeMm', 'Dicke (mm)')}
      {wahl('oberflaeche', 'Oberfläche', liste(OBERFLAECHE))}
      {wahl('kante', 'Kanten', liste(KANTENAUSFUEHRUNG), 'Vorgabe: sägerau')}
      {mass('masstoleranzMm', 'Länge, Breite ± (mm)', vorgaben?.laengeBreite ?? 'Vorgabe')}
      {mass('dickentoleranzMm', 'Dickentoleranz (mm)', dickenvorgabe(vorgaben, p.oberflaeche))}
      {wahl('farbe', 'Farbe', farben.map((x) => ({ wert: x, text: x })))}
      {wahl('rezyklat', 'Neuware oder Regenerat', REZYKLAT, 'wie die Platte')}
      {mass('ausgangsdickeMm', 'Dicke der Platte (mm)', 'nächste passende')}
    </>
  )
}

/** Werkstoffe für die Zuschnittfelder; geladen erst, wenn es einen Zuschnitt gibt. */
export function useWerkstoffe(gebraucht: boolean): readonly Werkstoff[] {
  const [werkstoffe, setWerkstoffe] = useState<readonly Werkstoff[]>([])
  useEffect(() => {
    if (!gebraucht) return
    const ctrl = new AbortController()
    getWerkstoffe('', ctrl.signal).then(setWerkstoffe, () => undefined)
    return () => ctrl.abort()
  }, [gebraucht])
  return werkstoffe
}

/** Artikel einer neuen Position; seine erste Einheit gilt für ihre Mengen, die Bezeichnung kommt beim Sichern vom Artikel. */
export function Artikelfeld({ p, name, falsch, onAendern }: { p: PositionFormular; name: string; falsch?: boolean; onAendern: (teil: (alt: PositionFormular) => PositionFormular) => void }) {
  const waehle = (nummer: string) => {
    onAendern((alt) => ({ ...alt, artikel: nummer }))
    if (!/^\S{3,}$/.test(nummer.trim())) return
    findArtikel(nummer.trim()).then((a) => {
      const einheit = a ? einheitenZu(a)[0] : undefined
      if (a && einheit) onAendern((alt) => (alt.artikel === nummer ? { ...alt, mengen: alt.mengen.map((z) => ({ ...z, einheit })) } : alt))
    }, () => undefined)
  }
  return <Auswahlliste zelle freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} data-spalte="bezeichnung" value={p.artikel} maxLength={40} placeholder="Artikelnummer oder Suchwort" keineTreffer="Kein Artikel gefunden." aria-label={`Artikel, ${name}`} aria-invalid={falsch} onChange={(e) => waehle(e.target.value)} />
}
