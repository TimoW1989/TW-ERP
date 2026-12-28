import { useEffect, useState } from 'react'
import { fehlertext } from '../../lib/api'
import { getArtikelvorschlaege, type Artikelunterschied, type Artikelvorschlag, type Auftragsposition } from '../../lib/auftrag'
import { useDarf } from '../../lib/berechtigungen'
import { neuerArtikelUrl } from '../../lib/artikelZumAuftrag'
import { sucheArtikelMitVorartikeln } from '../../lib/auswahlsuche'
import { Auswahlliste } from '../Auswahlliste'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
export type OrdneZu = (position: number, artikel: string, grund: string | null) => Promise<string | null>

/** Gegenüberstellung: So steht nie eine stille Verwechslung im Auftrag. */
export function Unterschiede({ artikel, unterschiede }: { artikel: string; unterschiede: readonly Artikelunterschied[] }) {
  return (
    <table className="tw-table tw-vo-gegenueber" aria-label={`Artikel ${artikel} weicht ab`}>
      <thead><tr><th scope="col"><span className="tw-visually-hidden">Merkmal</span></th><th scope="col">Im Auftrag</th><th scope="col">{`Artikel ${artikel}`}</th></tr></thead>
      <tbody>{unterschiede.map((u) => <tr key={u.merkmal}><th scope="row">{u.merkmal}</th><td>{u.bestellt}</td><td><strong className="tw-vo-ungeklaert">{u.artikel ?? 'keine Angabe'}</strong></td></tr>)}</tbody>
    </table>
  )
}

/** Artikel zu einem Teil ohne Artikel: der passende mit einem Klick, jeder andere erst nach der Gegenüberstellung und mit Grund. */
export function Artikelzuordnung({ auftrag, p, name, sperre, onZuordnen }: { auftrag: string; p: Auftragsposition; name: string; sperre: boolean; onZuordnen: OrdneZu }) {
  const [vorschlaege, setVorschlaege] = useState<Artikelvorschlag[]>([])
  const [nummer, setNummer] = useState('')
  const [gewaehlt, setGewaehlt] = useState<Artikelvorschlag | null>(null)
  const [grund, setGrund] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getArtikelvorschlaege(auftrag, p.nummer, undefined, ctrl.signal).then(setVorschlaege, () => undefined)
    return () => ctrl.abort()
  }, [auftrag, p.nummer])
  const nummern = nummer.trim()
  useEffect(() => {
    if (!/^\d{5,}$/.test(nummern)) return
    const ctrl = new AbortController()
    getArtikelvorschlaege(auftrag, p.nummer, nummern, ctrl.signal).then((l) => { setGewaehlt(l[0] ?? null); setFehler(l.length > 0 ? null : `${nummern} ist kein Artikel mit Zeichnung.`) }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [auftrag, p.nummer, nummern])
  const darf = useDarf()
  const passende = vorschlaege.filter((v) => v.unterschiede.length === 0).slice(0, 3)
  const x = gewaehlt?.nummer === nummern ? gewaehlt : null
  const anders = x !== null && x.unterschiede.length > 0
  const ordneZu = async (artikel: string, warum: string | null) => setFehler(await onZuordnen(p.nummer, artikel, warum))
  return (
    <div className="tw-vo-zuordnung">
      {passende.map((v) => (
        <p key={v.nummer} className="tw-vo-grund"><button type="button" className="tw-btn" disabled={sperre} aria-label={`Artikel ${v.nummer} zuordnen, ${name}`} onClick={() => void ordneZu(v.nummer, null)}>{`${v.nummer} zuordnen`}</button>
          <span className="tw-caption">{[v.bezeichnung, v.zeichnungsnummer ? `Zeichnung ${v.zeichnungsnummer} passt` : null, v.werkstoff].filter(Boolean).join(' · ')}</span></p>
      ))}
      <div className="tw-vo-grund">
        <div className="tw-label">{passende.length > 0 ? 'Anderen Artikel zuordnen' : 'Artikel zuordnen'}
          <Auswahlliste zelle freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} data-spalte="artikel" value={nummer} maxLength={40} placeholder="Artikelnummer oder Suchwort" keineTreffer="Kein Artikel gefunden." aria-label={`Artikel, ${name}`} onChange={(e) => { setNummer(e.target.value); setFehler(null) }} />
        </div>
        {anders ? <label className="tw-label">Grund, warum dieser Artikel richtig ist<input className="tw-input-cell" autoComplete="off" maxLength={200} data-spalte="artikelgrund" aria-label={`Grund für den abweichenden Artikel, ${name}`} value={grund} onChange={(e) => setGrund(e.target.value)} /></label> : null}
        {x ? <button type="button" className="tw-btn" disabled={sperre || (anders && !grund.trim())} onClick={() => void ordneZu(x.nummer, anders ? grund.trim() : null)}>{anders ? 'Trotzdem zuordnen' : 'Zuordnen'}</button> : null}
        {!x && p.zeichnungsnummer && darf('material.vorartikel.anlegen') ? <a className="tw-btn" aria-label={`Neuen Artikel anlegen, ${name}`} href={neuerArtikelUrl({ auftrag, position: p.nummer })}>Neuen Artikel anlegen</a> : null}
      </div>
      {anders ? <><p className="tw-va-hinweis" role="alert">{`Artikel ${x.nummer} ${x.bezeichnung} ist ein anderes Teil. Der Unterschied steht als Abweichung in der Auftragsbestätigung.`}</p><Unterschiede artikel={x.nummer} unterschiede={x.unterschiede} /></> : null}
      {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
    </div>
  )
}
