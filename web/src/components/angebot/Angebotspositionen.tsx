import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import {
  abweichungText, alternativeZu, altpreisText, EIGENTUM, gemeinsamerNachlass, gerechnetePosition, gerechneteZeile, hauptpositionen, MENGENZEILEN_MAX, mitNachlass, mitPreiseinheit, mitZaehlweise, neuePosition, neuerZuschnitt, unfertig, weitereMenge, ZAEHLWEISE,
  type Angebot, type Angebotsstamm, type Feldfehler, type NeueArt, type PositionFormular, type Werkzeugeigentum, type Zaehlweise, type ZeileFormular,
} from '../../lib/angebot'
import { einordnungText } from '../../lib/einordnung'
import { feldwert, formatNumber, preiswert } from '../../lib/format'
import { KANTENAUSFUEHRUNG, OBERFLAECHE } from '../../lib/material'
import { hrefFor } from '../../lib/router'
import { TOLERANZ_HINWEIS, toleranzText } from '../../lib/toleranz'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { Auswahlliste } from '../Auswahlliste'
import { StatusBadge } from '../StatusBadge'
import { Dickenwahl } from '../preise/Dickenwahl'
import { Plattenvorschlag } from '../preise/Plattenvorschlag'
import { Artikelfeld, Einheitenfeld, useWerkstoffe, Zuschnittfelder } from './Zuschnittfelder'
import { istOhneZeichnung } from '../../lib/vorartikel'

const ANGABEN = ['bezeichnung', 'mengen', 'art', 'zeichnungsnummer', 'index', 'kundenSachnummer', 'text', 'lieferzeitAt', 'preisgrund', 'werkstoff', 'oberflaeche', 'gewichtKg', 'bezeichnungEn', 'artikel', 'zaehlweise', 'sorte', 'farbe', 'rezyklat', 'laengeMm', 'breiteMm', 'staerkeMm', 'ausgangsdickeMm', 'dickentoleranzMm', 'masstoleranzMm', 'kante'] as const
const MENGENFELDER = ['menge', 'einheit', 'preiseinheit', 'nachlass', 'preis'] as const
const ANGABENNAME = { werkstoff: 'Werkstoff', oberflaeche: 'Oberfläche', gewichtKg: 'Gewicht' } as const
/** Fehler an diesen Feldern stehen in der aufgeklappten Fläche. */
const IM_MEHR: readonly string[] = ANGABEN.filter((x) => !['bezeichnung', 'mengen', 'art', 'artikel'].includes(x))
const ZAHLEN = new Intl.NumberFormat('de-DE')

/**
 * Positionen des Angebots: je Position eine Zeile je Menge, darunter aufgeklappt Text, Lieferzeit und Herkunft (F2). Preise und Werte kommen aus
 * `stand` (Antwort des Servers); ein Preis im Feld ist nur dann eine Eingabe, wenn ihn jemand getippt hat.
 */
export function Angebotspositionen({ positionen, stand, gesendet, stamm, fehler, waehrung, nurLesen, englisch = false, preise, rechnet, onAendern, onNeueKalkulation, onAusKalkulation }: {
  positionen: PositionFormular[]
  stand: Angebot
  /** Schlüssel der Positionen, aus denen `stand` gerechnet ist, in seiner Reihenfolge. */
  gesendet: readonly number[]
  stamm: Angebotsstamm | null
  fehler: Feldfehler
  waehrung: string
  nurLesen: boolean
  /** Der Beleg ist englisch: Jede Position braucht eine englische Bezeichnung. */
  englisch?: boolean
  /** Recht auf Nachlass, Preis von Hand und freie Positionen. */
  preise: boolean
  rechnet: boolean
  onAendern: (f: (alt: PositionFormular[]) => PositionFormular[]) => void
  onNeueKalkulation: (position: string) => void
  /** Öffnet die Suche nach einer freigegebenen Kalkulation; fehlt ohne Recht. */
  onAusKalkulation?: () => void
}) {
  const region = useRef<HTMLDivElement>(null)
  const [offen, setOffen] = useState<ReadonlySet<number>>(new Set())
  const [fokus, setFokus] = useState<{ zeile: number; spalte: string } | null>(null)
  useEffect(() => {
    if (fokus && region.current) fokussiere(feldInZeile(region.current, String(fokus.zeile), fokus.spalte))
  }, [fokus])

  const werkstoffe = useWerkstoffe(!nurLesen && positionen.some((p) => p.art === 'Zuschnitt'))
  /** Je Mengenzeile, was der Wechsel der Einheit aus der Menge gemacht hat. */
  const [umgerechnet, setUmgerechnet] = useState<Readonly<Record<number, string>>>({})
  const wandle = (key: number, tu: (alt: PositionFormular) => PositionFormular) => onAendern((alt) => alt.map((p) => (p.key === key ? tu(p) : p)))
  const setze = (key: number, teil: Partial<PositionFormular>) => wandle(key, (p) => ({ ...p, ...teil }))
  const setzeMenge = (p: PositionFormular, key: number, teil: Partial<ZeileFormular>) => wandle(p.key, (alt) => ({ ...alt, mengen: alt.mengen.map((z) => (z.key === key ? { ...z, ...teil } : z)) }))
  const merkeUmrechnung = (key: number, text: string | null) => setUmgerechnet((alt) => ({ ...Object.fromEntries(Object.entries(alt).filter(([k]) => Number(k) !== key)), ...(text === null ? {} : { [key]: text }) }))
  const klappe = (key: number) => setOffen((alt) => { const neu = new Set(alt); if (!neu.delete(key)) neu.add(key); return neu })
  const fuegeEin = (art: NeueArt, nach?: number) => einfuegen(art === 'Zuschnitt' ? neuerZuschnitt(positionen.findLast((p) => p.art === 'Zuschnitt')) : neuePosition(art), nach)
  const einfuegen = (neu: PositionFormular, nach?: number) => {
    onAendern((alt) => {
      const i = nach === undefined ? alt.length - 1 : alt.findIndex((p) => p.key === nach)
      return [...alt.slice(0, i + 1), neu, ...alt.slice(i + 1)]
    })
    setFokus({ zeile: neu.mengen[0]?.key ?? neu.key, spalte: neu.art === 'Zuschnitt' ? 'menge' : 'bezeichnung' })
  }
  const neueZeile = (p: PositionFormular) => {
    const z = weitereMenge(p)
    setze(p.key, { mengen: [...p.mengen, z] })
    setFokus({ zeile: z.key, spalte: 'menge' })
  }

  const zeilen = positionen.flatMap((p) => (p.mengen.length > 0 ? p.mengen.map((z) => ({ key: z.key, position: p })) : [{ key: p.key, position: p }]))
  const onTaste = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.defaultPrevented || !(e.target instanceof HTMLElement)) return
    const key = Number(e.target.closest<HTMLElement>('[data-zeile]')?.dataset.zeile)
    const i = zeilen.findIndex((z) => z.key === key)
    const zeile = zeilen[i]
    if (!zeile) return
    if (e.key === 'F2') { e.preventDefault(); klappe(zeile.position.key); return }
    if (e.key === 'Insert' && preise && !nurLesen) { e.preventDefault(); e.stopPropagation(); fuegeEin('Frei', zeile.position.key); return }
    const richtung = zeilenrichtung({ key: e.key, ctrlKey: e.ctrlKey, altKey: e.altKey, metaKey: e.metaKey, shiftKey: e.shiftKey, target: e.target })
    if (richtung === null) return
    e.preventDefault()
    const ziel = zeilen[i + richtung]
    if (ziel && region.current) fokussiere(feldInZeile(region.current, String(ziel.key), e.target.dataset.spalte ?? 'preis'))
  }

  return (
    <div ref={region} onKeyDown={onTaste}>
      {positionen.length === 0 ? <p className="tw-muted">Noch keine Position.</p> : (
        <div className="tw-tabelle-region tw-va-region">
          <table className="tw-table tw-va-zeilen" aria-labelledby="card-va-positionen" aria-busy={rechnet || undefined}>
            <thead>
              <tr>
                <th scope="col" className="tw-end">Pos.</th><th scope="col">Bezeichnung</th><th scope="col" className="tw-end">Menge</th><th scope="col">Einheit</th><th scope="col" className="tw-end">Grundpreis</th>
                <th scope="col" className="tw-end">Nachlass %</th><th scope="col" className="tw-end">Preis {waehrung}</th><th scope="col" className="tw-end">je</th><th scope="col" className="tw-end">Wert {waehrung}</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>
              </tr>
            </thead>
            {positionen.map((p, i) => {
              const name = p.nummer === null ? `neue Position ${i + 1}` : `Position ${p.nummer}`
              const gesichert = gerechnetePosition(stand, gesendet, p)
              const ort = `positionen[${i}]`
              const f = (feld: string) => fehler[`${ort}.${feld}`]
              const texte = [...ANGABEN.flatMap((feld) => f(feld) ?? []), ...p.mengen.flatMap((_, j) => MENGENFELDER.flatMap((feld) => f(`mengen[${j}].${feld}`) ?? []))]
              const gerechnet = p.mengen.map((z) => gerechneteZeile(stand, gesendet, p, z.menge))
              const brauchtGrund = p.mengen.some((z, j) => z.preis !== null && (gerechnet[j]?.ausgangspreis ?? null) === null)
              const zuschnitt = p.art === 'Zuschnitt'
              const dickenvorgabe = gesichert?.dickenvorgabe ? toleranzText(gesichert.dickenvorgabe) : undefined
              const auf = offen.has(p.key) || IM_MEHR.some((feld) => f(feld)) || (p.id === null && (p.art === 'Frei' || zuschnitt)) || (brauchtGrund && !gesichert?.preisgrund) || (englisch && !nurLesen && !gesichert?.bezeichnungEn)
              const angabe = (feld: 'zeichnungsnummer' | 'index' | 'kundenSachnummer' | 'lieferzeitAt' | 'preisgrund' | 'werkstoff' | 'oberflaeche' | 'gewichtKg' | 'bezeichnungEn' | 'dickentoleranzMm', label: string, max: number, mehr: { hinweis?: string; fest?: boolean; lesend?: string } = {}): ReactNode => (
                <label className="tw-label">{label}
                  {nurLesen || mehr.fest ? <span className="tw-va-fest">{p[feld] || mehr.lesend || '–'}</span> : (
                    <input className="tw-input-cell" autoComplete="off" maxLength={max} inputMode={feld === 'lieferzeitAt' ? 'numeric' : feld === 'gewichtKg' ? 'decimal' : undefined} aria-label={`${label}, ${name}`} placeholder={mehr.hinweis} aria-invalid={f(feld) ? true : undefined} value={p[feld]}
                      onChange={(e) => setze(p.key, { [feld]: e.target.value })} />
                  )}
                </label>
              )
              const bezug = stand.positionen.find((x) => x.id === gesichert?.bezug)?.nummer
              const haupt = positionen.findIndex((x) => x.key === p.haupt)
              const hauptname = haupt < 0 ? '' : `Position ${positionen[haupt]?.nummer ?? `${haupt + 1} (neu)`}`
              const auswaerts = p.zaehlweise !== 'Normal' || gesichert?.zaehlt === false
              const nachlass = gemeinsamerNachlass(p)
              const preisherkunft = [...new Set(gerechnet.flatMap((g) => g?.herkunft ?? []))]
              const alt = gerechnet.flatMap((g) => (g && altpreisText(g)) || [])
              const herkunft = [
                p.zaehlweise === 'Alternative' ? `Alternative zu ${hauptname || '…'}` : p.zaehlweise === 'Optional' ? `auf Wunsch${hauptname ? ` zu ${hauptname}` : ''}` : null,
                istOhneZeichnung(p.index) ? 'ohne Zeichnung' : [p.zeichnungsnummer, p.index ? `Index ${p.index}` : null].filter(Boolean).join(' '),
                p.art === 'Einmalkosten' ? `Einmalkosten${bezug ? ` zu Position ${bezug}` : ''}` : p.art === 'Text' ? 'Text' : [p.werkstoff, p.sorte].filter(Boolean).join(' ') || null,
                zuschnitt && p.laengeMm && p.breiteMm ? `${p.laengeMm} × ${p.breiteMm} × ${p.staerkeMm || p.ausgangsdickeMm || '…'} mm` : null, p.lieferzeitAt && p.art !== 'Text' ? `${p.lieferzeitAt} AT` : null,
              ].filter(Boolean)
              const vomArtikel = gesichert?.artikel ? { hinweis: 'vom Artikel' } : {}
              const kopf = (
                <>
                  <td className="tw-end">{p.nummer ?? 'neu'}</td>
                  <td className="tw-cell-wrap">
                    {nurLesen ? p.bezeichnung : p.art === 'Artikel' && p.id === null ? <Artikelfeld p={p} name={name} falsch={f('artikel') ? true : undefined} onAendern={(tu) => wandle(p.key, tu)} onEinheit={(t) => p.mengen.forEach((z) => merkeUmrechnung(z.key, t))} einheitText={(k) => stamm?.einheiten.find((x) => x.wert === k)?.text ?? k} /> : (
                      <input className="tw-input-cell" autoComplete="off" maxLength={200} data-spalte="bezeichnung" aria-label={`Bezeichnung, ${name}`} aria-invalid={f('bezeichnung') ? true : undefined} placeholder={zuschnitt ? 'Zuschnitt aus Platte' : undefined} value={p.bezeichnung} onChange={(e) => setze(p.key, { bezeichnung: e.target.value })} />
                    )}
                    {gesichert?.antwort?.antwort === 'Abgesagt' ? <span className="tw-va-absage"><StatusBadge tone="neutral">abgesagt</StatusBadge></span> : null}
                    <span className="tw-caption tw-va-herkunft">
                      {herkunft.join(' · ')}
                      {gesichert?.kalkulation ? <>{herkunft.length > 0 ? ' · ' : ''}<a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: gesichert.kalkulation, version: gesichert.kalkulationsversion ?? undefined })}>Kalkulation {gesichert.kalkulation}/{gesichert.kalkulationsversion}</a></> : null}
                    </span>
                  </td>
                </>
              )
              const aktionen = (
                <>
                  <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={auf} aria-label={`${auf ? 'Weniger' : 'Mehr'} Angaben, ${name}`} onClick={() => klappe(p.key)}>{auf ? 'Weniger' : 'Mehr'}</button>
                  {nurLesen ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${name} entfernen`} onClick={() => onAendern((alt) => alt.filter((x) => x.key !== p.key))}>×</button>}
                </>
              )
              return (
                <tbody key={p.key}>
                  {p.mengen.length === 0 ? <tr data-zeile={p.key}>{kopf}<td colSpan={7} className="tw-cell-wrap tw-va-textzelle">{p.text}</td><td className="tw-nowrap tw-end">{aktionen}</td></tr> : null}
                  {p.mengen.map((z, j) => {
                    const g = gerechnet[j] ?? null
                    const zf = (feld: string) => (f(`mengen[${j}].${feld}`) ? true : undefined)
                    const ort2 = `${name}${p.mengen.length > 1 ? `, Menge ${j + 1}` : ''}`
                    const fest = nurLesen || p.art === 'Einmalkosten'
                    const einheit = stamm?.einheiten.find((x) => x.wert === z.einheit)?.text ?? g?.einheitText ?? z.einheit
                    return (
                      <tr key={z.key} data-zeile={z.key} className={j > 0 ? 'tw-va-weitere' : undefined}>
                        {j === 0 ? kopf : <><td /><td /></>}
                        <td className="tw-end">{fest ? z.menge : <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="menge" aria-label={`Menge, ${ort2}`} aria-invalid={zf('menge')} value={z.menge} onChange={(e) => { setzeMenge(p, z.key, { menge: e.target.value }); if (z.key in umgerechnet) merkeUmrechnung(z.key, null) }} />}</td>
                        <td>{!nurLesen && p.art === 'Artikel' && stamm
                          ? <Einheitenfeld artikel={gesichert?.artikel ?? p.artikel} z={z} einheiten={stamm.einheiten} name={ort2} falsch={zf('einheit')} onAendern={(teil) => setzeMenge(p, z.key, teil)} onHinweis={(t) => merkeUmrechnung(z.key, t)} />
                          : !nurLesen && p.art === 'Frei' && stamm
                          ? <Auswahlliste zelle eintraege={stamm.einheiten.map((x) => ({ wert: x.wert, text: x.text }))} value={z.einheit} data-spalte="einheit" aria-label={`Einheit, ${ort2}`} aria-invalid={zf('einheit')} onChange={(e) => setzeMenge(p, z.key, { einheit: e.target.value })} />
                          : einheit}</td>
                        <td className="tw-end">{g?.ausgangspreis == null ? '–' : formatNumber(g.ausgangspreis)}</td>
                        <td className="tw-end">
                          {nurLesen || !preise || g?.ausgangspreis == null ? feldwert(g?.nachlass) || (g?.abweichung ? null : '–') : (
                            <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="nachlass" aria-label={`Nachlass in Prozent, ${ort2}`} aria-invalid={zf('nachlass')} value={z.nachlass} onChange={(e) => setzeMenge(p, z.key, { nachlass: e.target.value, preis: null })} />
                          )}
                          {g?.abweichung && z.nachlass === '' ? <span className="tw-caption tw-va-abweichung">{abweichungText(g.abweichung)}</span> : null}
                        </td>
                        <td className="tw-end">
                          {nurLesen || !preise || (g === null && unfertig(p)) ? (g?.preis == null ? '–' : formatNumber(g.preis)) : (
                            <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="preis" aria-label={`Preis, ${ort2}`} aria-invalid={zf('preis')} value={z.preis ?? preiswert(g?.preis)}
                              onChange={(e) => setzeMenge(p, z.key, { preis: e.target.value, nachlass: '' })} onBlur={() => { if (z.preis !== null && !z.preis.trim()) setzeMenge(p, z.key, { preis: null }) }} />
                          )}
                        </td>
                        <td className="tw-end">{fest || (g === null && unfertig(p)) ? ZAHLEN.format(g?.preiseinheit ?? 1) : (
                          <Auswahlliste zelle eintraege={(stamm?.preiseinheiten ?? [1, 10, 100, 1000]).map((x) => ({ wert: String(x), text: ZAHLEN.format(x) }))} value={z.preiseinheit || String(g?.preiseinheit ?? 1)} data-spalte="preiseinheit" aria-label={`Preis je, ${ort2}`} aria-invalid={zf('preiseinheit')}
                            onChange={(e) => setze(p.key, mitPreiseinheit(p, e.target.value, (x) => Number(x.preiseinheit) || gerechnet[p.mengen.indexOf(x)]?.preiseinheit || 1))} />
                        )}</td>
                        <td className="tw-end tw-nowrap">{g?.wert == null ? '–' : auswaerts ? `(${formatNumber(g.wert)})` : <strong>{formatNumber(g.wert)}</strong>}</td>
                        <td className="tw-nowrap tw-end">{j === 0 ? aktionen : nurLesen ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Menge ${j + 1} entfernen, ${name}`} onClick={() => setze(p.key, { mengen: p.mengen.filter((x) => x.key !== z.key) })}>×</button>}</td>
                      </tr>
                    )
                  })}
                  {!nurLesen && preise && p.mengen.length > 1 && gerechnet.some((g) => g?.ausgangspreis != null) ? (
                    <tr className="tw-va-weitere">
                      <td colSpan={5} className="tw-end"><span className="tw-caption">Nachlass für alle Mengen</span></td>
                      <td><input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`Nachlass in Prozent für alle Mengen, ${name}`} placeholder={nachlass === null ? 'versch.' : undefined} value={nachlass ?? ''}
                        onChange={(e) => { const wert = e.target.value; wandle(p.key, (alt) => mitNachlass(alt, wert, (z) => gerechnet[p.mengen.findIndex((x) => x.key === z.key)]?.ausgangspreis != null)) }} /></td>
                      <td colSpan={4} />
                    </tr>
                  ) : null}
                  {p.mengen.map((z) => (umgerechnet[z.key] ? <tr key={`umgerechnet-${z.key}`}><td /><td colSpan={9}><p className="tw-va-hinweis" role="status">{umgerechnet[z.key]}</p></td></tr> : null))}
                  {preisherkunft.length > 0 ? <tr><td /><td colSpan={9}><p className="tw-caption tw-va-belegzeilen">{`Preis: ${preisherkunft.join(' | ')}`}</p></td></tr> : null}
                  {alt.length > 0 ? <tr><td /><td colSpan={9}><p className="tw-caption tw-va-belegzeilen">{`Im alten Angebot: ${alt.join(' | ')}`}</p></td></tr> : null}
                  {nurLesen ? null : p.mengen.map((z, j) => {
                    const v = gerechnet[j]?.vorschlag
                    if (!v) return null
                    const menge = `${feldwert(v.menge)} ${gerechnet[j]?.einheitText ?? ''}`.trim()
                    return <tr key={`vorschlag-${z.key}`}><td /><td colSpan={9}><p className="tw-va-vorschlag">{v.text} Nur intern. <button type="button" className="tw-link" aria-label={`${menge} übernehmen, ${name}`} onClick={() => setzeMenge(p, z.key, { menge: feldwert(v.menge) })}>{menge} übernehmen</button></p></td></tr>
                  })}
                  {auf ? (
                    <tr>
                      <td />
                      <td colSpan={9}>
                        <div className="tw-va-mehr">
                          {zuschnitt && !nurLesen ? <Zuschnittfelder p={p} name={name} ort={ort} fehler={fehler} werkstoffe={werkstoffe} onAendern={(teil) => setze(p.key, teil)} /> : null}
                          {zuschnitt && nurLesen ? <Angabenliste p={p} /> : null}
                          <label className="tw-label tw-va-text">Text im Angebot
                            {nurLesen ? <span className="tw-va-fest">{p.text || '–'}</span> : <textarea className="tw-input-cell" rows={3} maxLength={1000} aria-label={`Text im Angebot, ${name}`} aria-invalid={f('text') ? true : undefined} value={p.text} onChange={(e) => setze(p.key, { text: e.target.value })} />}
                          </label>
                          {englisch || p.bezeichnungEn ? angabe('bezeichnungEn', 'Bezeichnung englisch', 200) : null}
                          {p.art !== 'Text' && p.art !== 'Einmalkosten' ? angabe('lieferzeitAt', 'Lieferzeit (Arbeitstage)', 3) : null}
                          {p.art === 'Kalkulation' || p.art === 'Frei' ? (
                            <label className="tw-check tw-va-haken"><input type="checkbox" checked={p.beistellung} disabled={nurLesen} aria-label={`Kunde stellt Material bei, ${name}`} onChange={(e) => setze(p.key, { beistellung: e.target.checked })} />Kunde stellt Material bei (Lieferzeit ab dessen Eingang)</label>
                          ) : null}
                          {p.art === 'Einmalkosten' ? (
                            <label className="tw-label">Eigentum
                              {nurLesen ? <span className="tw-va-fest">{p.eigentum ? EIGENTUM[p.eigentum] : '–'}</span>
                                : <Auswahlliste zelle leer="keine Angabe" value={p.eigentum} aria-label={`Eigentum, ${name}`} eintraege={Object.entries(EIGENTUM).map(([wert, text]) => ({ wert, text }))} onChange={(e) => setze(p.key, { eigentum: e.target.value as Werkzeugeigentum | '' })} />}
                            </label>
                          ) : null}
                          {p.art === 'Einmalkosten' || zuschnitt || (p.art === 'Artikel' && p.id === null) ? null : angabe('zeichnungsnummer', 'Zeichnung', 60, { fest: Boolean(gesichert?.artikel) })}
                          {p.art === 'Einmalkosten' || zuschnitt || (p.art === 'Artikel' && p.id === null) ? null : angabe('index', 'Index', 60, { fest: Boolean(gesichert?.artikel) })}
                          {p.art === 'Einmalkosten' ? null : angabe('kundenSachnummer', 'Sachnummer des Kunden', 60)}
                          {p.art === 'Einmalkosten' || zuschnitt ? null : angabe('werkstoff', 'Werkstoff', 120, vomArtikel)}
                          {p.art === 'Einmalkosten' || zuschnitt ? null : angabe('oberflaeche', 'Oberfläche laut Zeichnung', 120, vomArtikel)}
                          {p.art === 'Einmalkosten' || zuschnitt ? null : angabe('gewichtKg', 'Gewicht je Stück (kg)', 12, vomArtikel)}
                          {p.art === 'Artikel' && (gesichert?.dickenvorgabe || p.dickentoleranzMm) ? angabe('dickentoleranzMm', 'Dickentoleranz (mm)', 16, { hinweis: dickenvorgabe ?? TOLERANZ_HINWEIS, lesend: dickenvorgabe }) : null}
                          {p.art === 'Text' || p.art === 'Einmalkosten' ? null : <Zaehlwahl p={p} name={name} alle={positionen} nurLesen={nurLesen} falsch={f('zaehlweise') ? true : undefined} onAendern={(tu) => wandle(p.key, tu)} />}
                          {p.art !== 'Text' && (brauchtGrund || p.preisgrund || p.art === 'Frei') ? angabe('preisgrund', 'Preis kommt aus (nur intern)', 200, { hinweis: 'z. B. Schätzung, altes Angebot' }) : null}
                          {!nurLesen && p.art !== 'Text' && p.art !== 'Einmalkosten' && p.mengen.length < MENGENZEILEN_MAX ? <button type="button" className="tw-btn" onClick={() => neueZeile(p)}>Menge hinzufügen</button> : null}
                          {!nurLesen && zuschnitt && p.zaehlweise === 'Normal' && !unfertig(p) ? <button type="button" className="tw-btn" aria-label={`Alternative anlegen zu ${name}`} onClick={() => einfuegen(alternativeZu(p), p.key)}>Alternative anlegen</button> : null}
                        </div>
                      </td>
                    </tr>
                  ) : null}
                  {auf && gesichert && gesichert.belegzeilen.length > 0 ? (
                    <tr><td /><td colSpan={9}><p className="tw-caption tw-va-belegzeilen">{`Im Beleg: ${gesichert.belegzeilen.join(' | ')}`}</p></td></tr>
                  ) : null}
                  {(gesichert?.abweichungen ?? []).map((x) => (
                    <tr key={x.feld}><td /><td colSpan={9}><p className="tw-va-hinweis">{ANGABENNAME[x.feld]} weicht vom Artikel ab: hier „{x.angebot}“, am Artikel „{x.stamm}“.{nurLesen ? null : <> <button type="button" className="tw-link" aria-label={`${ANGABENNAME[x.feld]} vom Artikel übernehmen, ${name}`} onClick={() => setze(p.key, { [x.feld]: '' })}>Vom Artikel übernehmen</button></>}</p></td></tr>
                  ))}
                  {gesichert?.nachkalkulation ? <tr><td /><td colSpan={9}><p className="tw-va-hinweis">{gesichert.nachkalkulation}</p></td></tr> : null}
                  {gesichert?.neuer ? (
                    <tr><td /><td colSpan={9}><p className="tw-va-hinweis">Kalkulation {gesichert.kalkulation}: {gesichert.neuer.text}.{nurLesen ? null : <> <button type="button" className="tw-link" aria-label={`Neue Preise übernehmen, ${name}`} onClick={() => onNeueKalkulation(gesichert.id)}>Übernehmen</button></>}</p></td></tr>
                  ) : null}
                  {gesichert?.plattenvorschlag && !nurLesen ? (
                    <tr><td /><td colSpan={9}><Plattenvorschlag v={gesichert.plattenvorschlag} name={name} onUebernehmen={p.werkstoff ? () => setze(p.key, { sorte: gesichert.plattenvorschlag?.sorte ?? '', farbe: gesichert.plattenvorschlag?.farbe ?? '' }) : undefined} /></td></tr>
                  ) : null}
                  {gesichert?.dickenwahl && !nurLesen ? (
                    <tr><td /><td colSpan={9}><Dickenwahl {...gesichert.dickenwahl} waehrung={waehrung} je={`je ${gesichert.dickenwahl.dicken[0]?.preiseinheit === 1 ? '' : `${gesichert.dickenwahl.dicken[0]?.preiseinheit ?? ''} `}Stk`} name={name}
                      onWaehlen={(d) => setze(p.key, { ausgangsdickeMm: feldwert(d), staerkeMm: p.staerkeMm || p.ausgangsdickeMm })} /></td></tr>
                  ) : null}
                  {[...(gesichert?.hinweise ?? []), ...gerechnet.flatMap((g) => g?.hinweis ?? [])].map((h) => <tr key={h}><td /><td colSpan={9}><p className="tw-va-hinweis">{h}</p></td></tr>)}
                  {texte.length > 0 ? <tr><td /><td colSpan={9}><p className="tw-msg tw-msg-error" role="alert">{[...new Set(texte)].join(' ')}</p></td></tr> : null}
                </tbody>
              )
            })}
          </table>
        </div>
      )}
      {nurLesen ? null : (
        <p className="tw-vk-neu">
          {preise ? <button type="button" className="tw-btn" onClick={() => fuegeEin('Frei')}>Freie Position <span className="tw-btn-key" aria-hidden="true">Einfg</span></button> : null}
          <button type="button" className="tw-btn" onClick={() => fuegeEin('Zuschnitt')}>Zuschnitt</button>
          <button type="button" className="tw-btn" onClick={() => fuegeEin('Artikel')}>Lagerartikel</button>
          {onAusKalkulation ? <button type="button" className="tw-btn" onClick={onAusKalkulation}>Aus Kalkulation …</button> : null}
          <button type="button" className="tw-btn" onClick={() => fuegeEin('Text')}>Textposition</button>
          <span className="tw-caption">F2: Text, Werkstoff, Lieferzeit, Alternative und weitere Mengen</span>
        </p>
      )}
    </div>
  )
}

/** Ob die Position in die Summe zählt; Alternativen gehören immer zu einer Hauptposition, Wahlpositionen dürfen. */
function Zaehlwahl({ p, name, alle, nurLesen, falsch, onAendern }: { p: PositionFormular; name: string; alle: readonly PositionFormular[]; nurLesen: boolean; falsch?: boolean; onAendern: (tu: (alt: PositionFormular) => PositionFormular) => void }) {
  if (nurLesen) return <span className="tw-label">Zählt<span className="tw-va-fest">{ZAEHLWEISE[p.zaehlweise]}</span></span>
  const ziele = hauptpositionen(p, alle).map((x) => ({ wert: String(x.key), text: `${x.nummer === null ? `neu (${alle.indexOf(x) + 1}.)` : `Position ${x.nummer}`} ${x.bezeichnung || x.artikel}`.trim() }))
  return (
    <>
      <div className="tw-label">Zählt
        <Auswahlliste zelle value={p.zaehlweise} aria-label={`Zählt, ${name}`} aria-invalid={falsch} eintraege={Object.entries(ZAEHLWEISE).map(([wert, text]) => ({ wert, text }))} onChange={(e) => { const wert = e.target.value; onAendern((alt) => mitZaehlweise(alt, wert as Zaehlweise, alle)) }} />
      </div>
      {p.zaehlweise === 'Normal' ? null : (
        <div className="tw-label">Gehört zu
          <Auswahlliste zelle leer={p.zaehlweise === 'Optional' ? 'dem ganzen Angebot' : undefined} value={p.haupt === null ? '' : String(p.haupt)} aria-label={`Gehört zu, ${name}`} aria-invalid={falsch} eintraege={ziele} onChange={(e) => { const wert = e.target.value; onAendern((alt) => ({ ...alt, haupt: wert ? Number(wert) : null })) }} />
        </div>
      )}
    </>
  )
}

/** Zuschnitt beim Anzeigen: nur, was angegeben ist. */
function Angabenliste({ p }: { p: PositionFormular }) {
  const mm = (t: string) => (t ? `${t} mm` : '')
  const angaben = [
    ['Werkstoff', p.werkstoff], ['Sorte', p.sorte], ['Farbe', p.farbe], ['Länge × Breite', p.laengeMm && p.breiteMm ? `${p.laengeMm} × ${p.breiteMm} mm` : ''], ['Dicke', mm(p.staerkeMm)], ['Dicke der Platte', mm(p.ausgangsdickeMm)],
    ['Oberfläche', OBERFLAECHE[p.oberflaeche] ?? p.oberflaeche], ['Kanten', KANTENAUSFUEHRUNG[p.kante] ?? p.kante], ['Länge, Breite ±', mm(p.masstoleranzMm)], ['Dickentoleranz', mm(p.dickentoleranzMm)], ['Neuware oder Regenerat', einordnungText(p.rezyklat)],
  ] as const
  return <>{angaben.map(([label, wert]) => (wert ? <span key={label} className="tw-label">{label}<span className="tw-va-fest">{wert}</span></span> : null))}</>
}
