import { useEffect, useRef, useState } from 'react'
import { sucheArtikelMitVorartikeln, useArtikelZu } from '../../lib/auswahlsuche'
import { feldwert } from '../../lib/format'
import { getArtikelStamm, getWerkstoffe, OBERFLAECHE, type Form, type Werkstoff } from '../../lib/material'
import { BASISWAHL, dickeText, neueStufe, neueZeile, PREISBASIS, STUFEN_MAX, type Feldfehler, type Preisbasis, type Preiszeile, type ZeileFormular } from '../../lib/preise'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { Auswahlliste } from '../Auswahlliste'
import { Staffeltabelle } from './Staffeltabelle'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const OBERFLAECHEN = Object.entries(OBERFLAECHE).map(([wert, text]) => ({ wert, text }))
const mitDicke = (form: string) => form === 'Platte' || form === 'Blech'
const ZEILENFELDER = ['artikel', 'index', 'werkstoff', 'sorte', 'form', 'dickeVon', 'dickeBis', 'basis', 'staffel', 'preismenge', 'farbe', 'oberflaeche', 'bemerkung'] as const

/** Werkstoffe mit Sorten und die Halbzeugformen für Eingabe und Anzeige. */
function useStamm() {
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const [formen, setFormen] = useState<Form[]>([])
  useEffect(() => {
    const ctrl = new AbortController()
    getWerkstoffe('', ctrl.signal).then(setWerkstoffe, () => undefined)
    getArtikelStamm(ctrl.signal).then((s) => setFormen(s.formen), () => undefined)
    return () => ctrl.abort()
  }, [])
  return { werkstoffe, formen }
}

/** Bezeichnung unter der Artikelnummer; nachgeschlagen wird nur, was die Liste noch nicht mitbrachte. */
function Artikelname({ nummer, bekannt }: { nummer: string; bekannt: string }) {
  const artikel = useArtikelZu(bekannt ? '' : nummer)
  const text = bekannt || artikel?.bezeichnung
  return text ? <span className="tw-caption">{text}</span> : null
}

/** Zeilen einer Preisliste zum Lesen (VK13 und freigegebene Versionen). */
export function Preiszeilenansicht({ zeilen, waehrung }: { zeilen: readonly Preiszeile[]; waehrung: string }) {
  const { formen } = useStamm()
  const formtext = (form: string | null) => formen.find((f) => f.form === form)?.bezeichnung ?? form
  if (zeilen.length === 0) return <p className="tw-muted">Noch keine Zeilen.</p>
  return (
    <div className="tw-tabelle-region">
      <table className="tw-table">
        <thead><tr><th scope="col" className="tw-end">Zeile</th><th scope="col">Gilt für</th><th scope="col">Dicke</th><th scope="col">Preis</th><th scope="col">Bemerkung</th></tr></thead>
        <tbody>
          {zeilen.map((z) => (
            <tr key={z.id}>
              <td className="tw-end">{z.nr}</td>
              <td className="tw-cell-wrap">{z.artikel ? <><span className="tw-mono">{z.artikel}</span>{z.index ? ` Index ${z.index}` : ''} {z.artikelBezeichnung}</> : [z.werkstoff, z.sorte, formtext(z.form), z.farbe, z.oberflaeche ? (OBERFLAECHE[z.oberflaeche] ?? z.oberflaeche) : null].filter(Boolean).join(' · ')}</td>
              <td className="tw-nowrap">{z.artikel ? '–' : dickeText(z.dickeVon, z.dickeBis)}</td>
              <td><Staffeltabelle staffel={z.staffel} basis={z.basis} preismenge={z.preismenge} waehrung={waehrung} /></td>
              <td className="tw-cell-wrap">{z.bemerkung ?? '–'}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/**
 * Zeilen bearbeiten: eine Tabellenzeile je Artikel oder Preisgruppe, darunter aufgeklappt Staffel und seltene Angaben. Enter führt in dieselbe Spalte
 * der nächsten Zeile, in der letzten beginnt es eine neue; Einfg fügt darunter ein.
 */
export function Preiszeilen({ zeilen, fehler, waehrung, basis, onAendern }: {
  zeilen: ZeileFormular[]
  fehler: Feldfehler
  waehrung: string
  /** Vorgabe der Einheit für neue Preisgruppen. */
  basis: Preisbasis
  onAendern: (f: (alt: ZeileFormular[]) => ZeileFormular[]) => void
}) {
  const { werkstoffe, formen } = useStamm()
  const region = useRef<HTMLDivElement>(null)
  const [offen, setOffen] = useState<ReadonlySet<number>>(new Set())
  const [fokus, setFokus] = useState<{ zeile: number; spalte: string } | null>(null)
  useEffect(() => {
    if (fokus && region.current) fokussiere(feldInZeile(region.current, String(fokus.zeile), fokus.spalte))
  }, [fokus])

  const setze = (key: number, teil: Partial<ZeileFormular>) => onAendern((alt) => alt.map((z) => (z.key === key ? { ...z, ...teil } : z)))
  const fuegeEin = (art: ZeileFormular['art'], nach?: number) => {
    const i = nach === undefined ? zeilen.length - 1 : zeilen.findIndex((z) => z.key === nach)
    const vorige = zeilen[i]
    const neu = neueZeile(art, basis, vorige)
    onAendern((alt) => [...alt.slice(0, i + 1), neu, ...alt.slice(i + 1)])
    setFokus({ zeile: neu.key, spalte: art === 'artikel' ? 'schluessel' : neu.werkstoff ? 'dickeVon' : 'schluessel' })
  }
  const klappe = (key: number, auf: boolean) => setOffen((alt) => { const neu = new Set(alt); if (auf) neu.add(key); else neu.delete(key); return neu })
  const neueStaffel = (z: ZeileFormular) => {
    const s = neueStufe()
    setze(z.key, { staffel: [...z.staffel, s] })
    klappe(z.key, true)
    setFokus({ zeile: z.key, spalte: `ab${s.key}` })
  }

  const onTaste = (e: React.KeyboardEvent<HTMLDivElement>) => {
    if (e.defaultPrevented || !(e.target instanceof HTMLElement)) return
    const key = Number(e.target.closest<HTMLElement>('[data-zeile]')?.dataset.zeile)
    const i = zeilen.findIndex((z) => z.key === key)
    const zeile = zeilen[i]
    if (!zeile) return
    if (e.key === 'Insert') { e.preventDefault(); fuegeEin(zeile.art, zeile.key); return }
    const richtung = zeilenrichtung({ key: e.key, ctrlKey: e.ctrlKey, altKey: e.altKey, metaKey: e.metaKey, shiftKey: e.shiftKey, target: e.target })
    if (richtung === null) return
    e.preventDefault()
    const ziel = zeilen[i + richtung]
    if (ziel && region.current) fokussiere(feldInZeile(region.current, String(ziel.key), e.target.dataset.spalte ?? 'preis'))
    else if (richtung === 1 && e.key === 'Enter') fuegeEin(zeile.art, zeile.key)
  }

  return (
    <div ref={region} onKeyDown={onTaste}>
      {zeilen.length === 0 ? <p className="tw-muted">Eine Preisgruppe gilt für alle Halbzeuge aus Werkstoff, Sorte, Form und Dicke, ein Artikelpreis nur für diesen Artikel und geht vor.</p> : (
        <div className="tw-tabelle-region">
          <table className="tw-table tw-vk-zeilen">
            <thead>
              <tr>
                <th scope="col" className="tw-end">Zeile</th><th scope="col">Werkstoff oder Artikel</th><th scope="col">Sorte</th><th scope="col">Form</th><th scope="col">Dicke von mm</th><th scope="col">bis mm</th>
                <th scope="col">Preis {waehrung || ''}</th><th scope="col">je</th><th scope="col">Staffel</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>
              </tr>
            </thead>
            {zeilen.map((z, i) => {
              const nr = i + 1
              const f = (feld: string) => fehler[`zeilen[${i}].${feld}`]
              const texte = ZEILENFELDER.flatMap((feld) => f(feld) ?? [])
              const werkstoff = werkstoffe.find((w) => w.nummer === z.werkstoff)
              const sorten = (werkstoff?.sorten ?? []).filter((s) => !s.gesperrt || s.bezeichnung === z.sorte)
              const farben = sorten.find((s) => s.bezeichnung === z.sorte)?.farben ?? []
              const auf = offen.has(z.key) || Boolean(f('farbe') ?? f('oberflaeche') ?? f('preismenge') ?? f('bemerkung')) || (z.staffel.length > 1 && Boolean(f('staffel')))
              const erste = z.staffel[0]
              const eingabe = (feld: 'dickeVon' | 'dickeBis' | 'index' | 'farbe' | 'bemerkung' | 'preismenge', label: string, mehr: { zahl?: boolean; max?: number; gesperrt?: boolean } = {}) => (
                <input className={mehr.zahl ? 'tw-input-cell tw-input-end' : 'tw-input-cell'} inputMode={mehr.zahl ? 'decimal' : undefined} autoComplete="off" maxLength={mehr.max ?? 40} disabled={mehr.gesperrt} data-spalte={feld} aria-label={`${label}, Zeile ${nr}`}
                  aria-invalid={f(feld) ? true : undefined} value={z[feld]} onChange={(e) => setze(z.key, { [feld]: e.target.value })} />
              )
              const preis = (s: ZeileFormular['staffel'][number], label: string, spalte: string) => (
                <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte={spalte} aria-label={label} aria-invalid={f('staffel') ? true : undefined} value={s.preis}
                  onChange={(e) => setze(z.key, { staffel: z.staffel.map((x) => (x.key === s.key ? { ...x, preis: e.target.value } : x)) })} />
              )
              return (
                <tbody key={z.key} data-zeile={z.key}>
                  <tr>
                    <td className="tw-end">{nr}</td>
                    {z.art === 'artikel' ? (
                      <>
                        <td colSpan={3} className="tw-vk-artikel">
                          <Auswahlliste zelle freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={z.artikel} maxLength={40} placeholder="Artikelnummer oder Suchwort" keineTreffer="Kein Artikel gefunden." data-spalte="schluessel"
                            aria-label={`Artikel, Zeile ${nr}`} aria-invalid={f('artikel') ? true : undefined} onChange={(e) => setze(z.key, { artikel: e.target.value, artikelBezeichnung: '' })} />
                          <Artikelname nummer={z.artikel} bekannt={z.artikelBezeichnung} />
                        </td>
                        <td colSpan={2}><label className="tw-vk-index">Index {eingabe('index', 'Index')}</label></td>
                      </>
                    ) : (
                      <>
                        <td><Auswahlliste zelle filter eintraege={werkstoffe.filter((w) => !w.gesperrt || w.nummer === z.werkstoff).map((w) => ({ wert: w.nummer, text: w.nummer, suche: `${w.bezeichnung} ${w.kurzname ?? ''}` }))} value={z.werkstoff} data-spalte="schluessel" aria-label={`Werkstoff, Zeile ${nr}`}
                          aria-invalid={f('werkstoff') ? true : undefined} onChange={(e) => setze(z.key, { werkstoff: e.target.value, sorte: '', farbe: '' })} /></td>
                        <td><Auswahlliste zelle leer="ohne" eintraege={sorten.map((s) => ({ wert: s.bezeichnung, text: s.bezeichnung }))} value={z.sorte} data-spalte="sorte" aria-label={`Sorte, Zeile ${nr}`} aria-invalid={f('sorte') ? true : undefined} onChange={(e) => setze(z.key, { sorte: e.target.value, farbe: '' })} /></td>
                        <td><Auswahlliste zelle eintraege={formen.filter((x) => x.form !== 'Teil').map((x) => ({ wert: x.form, text: x.bezeichnung }))} value={z.form} data-spalte="form" aria-label={`Form, Zeile ${nr}`} aria-invalid={f('form') ? true : undefined}
                          onChange={(e) => setze(z.key, { form: e.target.value, ...(mitDicke(e.target.value) ? {} : { dickeVon: '', dickeBis: '', oberflaeche: '' }) })} /></td>
                        <td>{eingabe('dickeVon', 'Dicke von', { zahl: true, gesperrt: !mitDicke(z.form) })}</td>
                        <td>{eingabe('dickeBis', 'Dicke bis', { zahl: true, gesperrt: !mitDicke(z.form) })}</td>
                      </>
                    )}
                    <td>{erste ? preis(erste, `Preis, Zeile ${nr}`, 'preis') : null}</td>
                    <td><Auswahlliste zelle eintraege={BASISWAHL} value={z.basis} data-spalte="basis" aria-label={`Preis je, Zeile ${nr}`} aria-invalid={f('basis') ? true : undefined} onChange={(e) => setze(z.key, { basis: e.target.value as Preisbasis })} /></td>
                    <td className="tw-nowrap">
                      {z.staffel.length > 1
                        ? <button type="button" className="tw-link" aria-expanded={auf} aria-label={`${z.staffel.length} Stufen, Zeile ${nr}`} onClick={() => klappe(z.key, !offen.has(z.key))}>{z.staffel.length} Stufen</button>
                        : <button type="button" className="tw-link" aria-label={`+ Stufe, Zeile ${nr}`} onClick={() => neueStaffel(z)}>+ Stufe</button>}
                    </td>
                    <td className="tw-nowrap">
                      <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={auf} aria-label={`${auf ? 'Weniger' : 'Mehr'} Angaben, Zeile ${nr}`} onClick={() => klappe(z.key, !offen.has(z.key))}>{auf ? 'Weniger' : 'Mehr'}</button>
                      <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Zeile ${nr} entfernen`} onClick={() => onAendern((alt) => alt.filter((x) => x.key !== z.key))}>×</button>
                    </td>
                  </tr>
                  {auf ? (
                    <tr className="tw-vk-mehr">
                      <td />
                      <td colSpan={9}>
                        <div className="tw-vk-mehr-inhalt">
                          <div role="group" aria-label={`Staffel, Zeile ${nr}`}>
                            <p className="tw-label">Staffel, der Preis gilt für die ganze Menge</p>
                            <div className="tw-fl-staffel">
                              {z.staffel.map((s, n) => (
                                <div key={s.key} className="tw-form-row">
                                  {n === 0 ? <span className="tw-fl-ab">ab 0 {PREISBASIS[z.basis]}: {s.preis || '–'}</span> : (
                                    <>
                                      <label className="tw-fl-ab">ab{' '}<input className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" data-spalte={`ab${s.key}`} aria-label={`Stufe ${n + 1} ab Menge, Zeile ${nr}`} aria-invalid={f('staffel') ? true : undefined} value={s.ab}
                                        onChange={(e) => setze(z.key, { staffel: z.staffel.map((x) => (x.key === s.key ? { ...x, ab: e.target.value } : x)) })} />{` ${PREISBASIS[z.basis]}`}</label>
                                      <span className="tw-vk-stufenpreis">{preis(s, `Preis Stufe ${n + 1}, Zeile ${nr}`, `preis${n}`)}</span>
                                      <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Stufe ${n + 1} entfernen, Zeile ${nr}`} onClick={() => setze(z.key, { staffel: z.staffel.filter((x) => x.key !== s.key) })}>×</button>
                                    </>
                                  )}
                                </div>
                              ))}
                            </div>
                            {z.staffel.length < STUFEN_MAX ? <button type="button" className="tw-link" onClick={() => neueStaffel(z)}>Stufe hinzufügen</button> : null}
                          </div>
                          <div className="tw-vk-zusatz">
                            {z.art === 'gruppe' ? (
                              <>
                                <label className="tw-label">Farbe
                                  {farben.length > 0 || z.farbe ? <Auswahlliste zelle leer="alle Farben" eintraege={[...new Set([...farben, ...(z.farbe ? [z.farbe] : [])])].map((x) => ({ wert: x, text: x }))} value={z.farbe} aria-label={`Farbe, Zeile ${nr}`} onChange={(e) => setze(z.key, { farbe: e.target.value })} /> : eingabe('farbe', 'Farbe')}
                                </label>
                                {mitDicke(z.form) ? <label className="tw-label">Oberfläche<Auswahlliste zelle leer="alle Oberflächen" eintraege={OBERFLAECHEN} value={z.oberflaeche} aria-label={`Oberfläche, Zeile ${nr}`} onChange={(e) => setze(z.key, { oberflaeche: e.target.value })} /></label> : null}
                              </>
                            ) : null}
                            <label className="tw-label">Preis gilt je … {PREISBASIS[z.basis]}{eingabe('preismenge', 'Preismenge', { zahl: true })}</label>
                            <label className="tw-label">Bemerkung{eingabe('bemerkung', 'Bemerkung', { max: 200 })}</label>
                          </div>
                        </div>
                      </td>
                    </tr>
                  ) : null}
                  {texte.length > 0 ? <tr><td /><td colSpan={9}><p className="tw-msg tw-msg-error" role="alert">{texte.join(' ')}</p></td></tr> : null}
                </tbody>
              )
            })}
          </table>
        </div>
      )}
      <p className="tw-vk-neu">
        <button type="button" className="tw-btn" onClick={() => fuegeEin('gruppe')}>Preisgruppe hinzufügen</button>
        <button type="button" className="tw-btn" onClick={() => fuegeEin('artikel')}>Artikel hinzufügen</button>
        {zeilen.length > 0 ? <span className="tw-caption">Einfg: Zeile darunter{zeilen.length > 1 ? ` · ${feldwert(zeilen.length)} Zeilen` : ''}</span> : null}
      </p>
    </div>
  )
}
