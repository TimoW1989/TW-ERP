import { useEffect, useState } from 'react'
import { mitOberflaeche, type Zuschnittangaben, type Feldfehler, type PositionFormular, type ZeileFormular, type Zuschnittmasse } from '../../lib/angebot'
import { sucheArtikelMitVorartikeln, useArtikelZu } from '../../lib/auswahlsuche'
import { findArtikel, getWerkstoffe, KANTENAUSFUEHRUNG, OBERFLAECHE, umrechnen, type Werkstoff } from '../../lib/material'
import { feldwert, parseNumber } from '../../lib/format'
import { einheitenZu } from '../../lib/preise'
import { dickenvorgabe, useToleranzen } from '../../lib/toleranz'
import { Auswahlliste } from '../Auswahlliste'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const liste = (texte: Readonly<Record<string, string>>) => Object.entries(texte).map(([wert, text]) => ({ wert, text }))
const REZYKLAT = [{ wert: 'Neuware', text: 'Neuware' }, { wert: 'Rezyklat', text: 'Regenerat' }]
type Massfeld = { [K in keyof Zuschnittmasse]: Zuschnittmasse[K] extends number | null ? K : never }[keyof Zuschnittmasse]

/** Material, Maße und Ausführung eines Zuschnitts, in der Reihenfolge, in der sie am Telefon kommen. Was fehlt, sucht die Preisauskunft oder nennt der Hinweis vor dem Ausgeben. */
export function Zuschnittfelder({ p, name, ort, fehler, werkstoffe, onAendern }: {
  p: Zuschnittangaben
  /** „Position 10“ für die Beschriftung. */
  name: string
  /** Pfad der Position in den Feldfehlern. */
  ort: string
  fehler: Feldfehler
  werkstoffe: readonly Werkstoff[]
  onAendern: (teil: Partial<Zuschnittangaben>) => void
}) {
  const vorgaben = useToleranzen()
  const [verworfen, setVerworfen] = useState<string | null>(null)
  const setzeOberflaeche = (wert: string) => {
    const neu = mitOberflaeche(p, wert)
    onAendern(neu.teil)
    setVerworfen(neu.verworfen === null ? null : `Die Dickentoleranz ${neu.verworfen} galt für ${wert === 'Pressblank' ? 'gehobelt' : 'pressblank'}. Jetzt gilt die übliche${vorgaben ? ` (${dickenvorgabe(vorgaben, wert)} mm)` : ''}.`)
  }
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
      <Auswahlliste zelle leer={leer} value={p[feld]} disabled={eintraege.length === 0} eintraege={eintraege} aria-label={`${label}, ${name}`} aria-invalid={falsch(feld)} onChange={(e) => { if (feld === 'oberflaeche') setzeOberflaeche(e.target.value); else onAendern(feld === 'sorte' ? { sorte: e.target.value, farbe: '' } : { [feld]: e.target.value }) }} />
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
      {verworfen && !p.dickentoleranzMm ? <p className="tw-va-hinweis tw-va-text" role="status">{verworfen}</p> : null}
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

/** Einheit einer Artikelposition: nur, worin sich der Artikel umrechnen lässt. Ein Wechsel rechnet die Menge mit um und sagt es; ein Preis von Hand galt für die alte Einheit und fällt weg. */
export function Einheitenfeld({ artikel, z, einheiten, name, falsch, onAendern, onHinweis }: {
  artikel: string
  z: ZeileFormular
  einheiten: readonly { wert: string; text: string; nachkommastellen: number }[]
  name: string
  falsch?: boolean
  onAendern: (teil: Partial<ZeileFormular>) => void
  onHinweis: (text: string | null) => void
}) {
  const a = useArtikelZu(artikel)
  const text = (kennung: string) => einheiten.find((e) => e.wert === kennung)?.text ?? kennung
  const wahl = a ? [...new Set([...einheitenZu(a), z.einheit])].map((wert) => ({ wert, text: text(wert) })) : einheiten.map(({ wert, text: t }) => ({ wert, text: t }))
  const wechsle = (nach: string) => {
    if (nach === z.einheit) return
    const menge = parseNumber(z.menge)
    const preisWeg = z.preis === null ? '' : ' Der Preis von Hand galt für die alte Einheit und ist gelöscht.'
    if (!a || !(menge > 0)) {
      onAendern({ einheit: nach, preis: null })
      onHinweis(z.menge.trim() ? `Die Menge gilt jetzt in ${text(nach)}, bitte prüfen.${preisWeg}` : preisWeg.trim() || null)
      return
    }
    // Bis zur Antwort steht keine Menge da: Die alte Zahl mit der neuen Einheit wäre ein anderer Auftrag.
    onAendern({ einheit: nach, menge: '', preis: null })
    umrechnen({ basiseinheit: a.basiseinheit, einheiten: a.einheiten.map(({ einheit, zaehler, nenner }) => ({ einheit, zaehler, nenner })), wert: menge, von: z.einheit, nach, artikel: a.nummer }).then((r) => {
      const stellen = einheiten.find((e) => e.wert === nach)?.nachkommastellen ?? 3
      const neu = r.ergebnis.wert
      if (stellen === 0 && !Number.isInteger(neu)) { onHinweis(`${z.menge.trim()} ${text(z.einheit)} sind keine ganze Zahl in ${text(nach)} (${feldwert(Math.round(neu * 1000) / 1000)}). Bitte die Menge eintragen.${preisWeg}`); return }
      onAendern({ menge: feldwert(neu) })
      onHinweis(`${z.menge.trim()} ${text(z.einheit)} = ${feldwert(neu)} ${text(nach)}${preisWeg ? `.${preisWeg}` : ''}`)
    }, () => onHinweis(`${z.menge.trim()} ${text(z.einheit)} ließen sich nicht in ${text(nach)} umrechnen. Bitte die Menge eintragen.${preisWeg}`))
  }
  return <Auswahlliste zelle eintraege={wahl} value={z.einheit} data-spalte="einheit" aria-label={`Einheit, ${name}`} aria-invalid={falsch} onChange={(e) => wechsle(e.target.value)} />
}

/** Artikel einer neuen Position; seine erste Einheit gilt für ihre Mengen, die Bezeichnung kommt beim Sichern vom Artikel. */
export function Artikelfeld({ p, name, falsch, onAendern, onEinheit, einheitText }: { p: PositionFormular; name: string; falsch?: boolean; onEinheit: (hinweis: string | null) => void; einheitText: (kennung: string) => string; onAendern: (teil: (alt: PositionFormular) => PositionFormular) => void }) {
  const waehle = (nummer: string) => {
    onAendern((alt) => ({ ...alt, artikel: nummer }))
    if (!/^\S{3,}$/.test(nummer.trim())) return
    findArtikel(nummer.trim()).then((a) => {
      const einheit = a ? einheitenZu(a)[0] : undefined
      if (!a || !einheit) return
      onAendern((alt) => (alt.artikel === nummer ? { ...alt, mengen: alt.mengen.map((z) => ({ ...z, einheit })) } : alt))
      onEinheit(p.mengen.some((z) => z.einheit !== einheit && z.menge.trim()) ? `Dieser Artikel wird in ${einheitText(einheit)} verkauft; bitte die Menge prüfen.` : null)
    }, () => undefined)
  }
  return <Auswahlliste zelle freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} data-spalte="bezeichnung" value={p.artikel} maxLength={40} placeholder="Artikelnummer oder Suchwort" keineTreffer="Kein Artikel gefunden." aria-label={`Artikel, ${name}`} aria-invalid={falsch} onChange={(e) => waehle(e.target.value)} />
}
