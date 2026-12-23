import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { abweichungText, EIGENTUM, gerechneteZeile, MENGENZEILEN_MAX, mitPreiseinheit, neueMenge, neuePosition, type Angebot, type Angebotsstamm, type Feldfehler, type PositionFormular, type Werkzeugeigentum, type ZeileFormular } from '../../lib/angebot'
import { feldwert, formatNumber, preiswert } from '../../lib/format'
import { hrefFor } from '../../lib/router'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { Auswahlliste } from '../Auswahlliste'

const ANGABEN = ['bezeichnung', 'mengen', 'art', 'zeichnungsnummer', 'index', 'kundenSachnummer', 'text', 'lieferzeitAt', 'preisgrund', 'werkstoff', 'oberflaeche', 'gewichtKg', 'bezeichnungEn'] as const
const MENGENFELDER = ['menge', 'einheit', 'preiseinheit', 'nachlass', 'preis'] as const
const ANGABENNAME = { werkstoff: 'Werkstoff', oberflaeche: 'Oberfläche', gewichtKg: 'Gewicht' } as const
const ZAHLEN = new Intl.NumberFormat('de-DE')

/**
 * Positionen des Angebots: je Position eine Zeile je Menge, darunter aufgeklappt Text, Lieferzeit und Herkunft (F2). Preise und Werte kommen aus
 * `stand` (Antwort des Servers); ein Preis im Feld ist nur dann eine Eingabe, wenn ihn jemand getippt hat.
 */
export function Angebotspositionen({ positionen, stand, gesendet, stamm, fehler, waehrung, nurLesen, englisch = false, preise, rechnet, onAendern, onNeueKalkulation }: {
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
}) {
  const region = useRef<HTMLDivElement>(null)
  const [offen, setOffen] = useState<ReadonlySet<number>>(new Set())
  const [fokus, setFokus] = useState<{ zeile: number; spalte: string } | null>(null)
  useEffect(() => {
    if (fokus && region.current) fokussiere(feldInZeile(region.current, String(fokus.zeile), fokus.spalte))
  }, [fokus])

  const setze = (key: number, teil: Partial<PositionFormular>) => onAendern((alt) => alt.map((p) => (p.key === key ? { ...p, ...teil } : p)))
  const setzeMenge = (p: PositionFormular, key: number, teil: Partial<ZeileFormular>) => setze(p.key, { mengen: p.mengen.map((z) => (z.key === key ? { ...z, ...teil } : z)) })
  const klappe = (key: number) => setOffen((alt) => { const neu = new Set(alt); if (!neu.delete(key)) neu.add(key); return neu })
  const fuegeEin = (art: 'Frei' | 'Text', nach?: number) => {
    const neu = neuePosition(art)
    onAendern((alt) => {
      const i = nach === undefined ? alt.length - 1 : alt.findIndex((p) => p.key === nach)
      return [...alt.slice(0, i + 1), neu, ...alt.slice(i + 1)]
    })
    setFokus({ zeile: neu.mengen[0]?.key ?? neu.key, spalte: 'bezeichnung' })
  }
  const neueZeile = (p: PositionFormular) => {
    const z = neueMenge(p.mengen[0]?.einheit)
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
                <th scope="col" className="tw-end">Pos.</th><th scope="col">Bezeichnung</th><th scope="col" className="tw-end">Menge</th><th scope="col">Einheit</th><th scope="col" className="tw-end">Kalkuliert</th>
                <th scope="col" className="tw-end">Nachlass %</th><th scope="col" className="tw-end">Preis {waehrung}</th><th scope="col" className="tw-end">je</th><th scope="col" className="tw-end">Wert {waehrung}</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>
              </tr>
            </thead>
            {positionen.map((p, i) => {
              const name = p.nummer === null ? `neue Position ${i + 1}` : `Position ${p.nummer}`
              const gesichert = stand.positionen.find((x) => x.id === p.id)
              const ort = `positionen[${i}]`
              const f = (feld: string) => fehler[`${ort}.${feld}`]
              const texte = [...ANGABEN.flatMap((feld) => f(feld) ?? []), ...p.mengen.flatMap((_, j) => MENGENFELDER.flatMap((feld) => f(`mengen[${j}].${feld}`) ?? []))]
              const gerechnet = p.mengen.map((z) => gerechneteZeile(stand, gesendet, p, z.menge))
              const brauchtGrund = p.mengen.some((z, j) => z.preis !== null && (gerechnet[j]?.ausgangspreis ?? null) === null)
              const auf = offen.has(p.key) || ['text', 'lieferzeitAt', 'preisgrund', 'zeichnungsnummer', 'index', 'kundenSachnummer', 'werkstoff', 'oberflaeche', 'gewichtKg', 'bezeichnungEn'].some((feld) => f(feld)) || (p.id === null && p.art === 'Frei') || (brauchtGrund && !gesichert?.preisgrund) || (englisch && !nurLesen && !gesichert?.bezeichnungEn)
              const angabe = (feld: 'zeichnungsnummer' | 'index' | 'kundenSachnummer' | 'lieferzeitAt' | 'preisgrund' | 'werkstoff' | 'oberflaeche' | 'gewichtKg' | 'bezeichnungEn', label: string, max: number, mehr: { hinweis?: string; fest?: boolean } = {}): ReactNode => (
                <label className="tw-label">{label}
                  {nurLesen || mehr.fest ? <span className="tw-va-fest">{p[feld] || '–'}</span> : (
                    <input className="tw-input-cell" autoComplete="off" maxLength={max} inputMode={feld === 'lieferzeitAt' ? 'numeric' : feld === 'gewichtKg' ? 'decimal' : undefined} aria-label={`${label}, ${name}`} placeholder={mehr.hinweis} aria-invalid={f(feld) ? true : undefined} value={p[feld]}
                      onChange={(e) => setze(p.key, { [feld]: e.target.value })} />
                  )}
                </label>
              )
              const bezug = stand.positionen.find((x) => x.id === gesichert?.bezug)?.nummer
              const herkunft = [
                [p.zeichnungsnummer, p.index ? `Index ${p.index}` : null].filter(Boolean).join(' '),
                p.art === 'Einmalkosten' ? `Einmalkosten${bezug ? ` zu Position ${bezug}` : ''}` : p.art === 'Text' ? 'Text' : p.werkstoff || null, p.lieferzeitAt && p.art !== 'Text' ? `${p.lieferzeitAt} AT` : null,
              ].filter(Boolean)
              const vomArtikel = gesichert?.artikel ? { hinweis: 'vom Artikel' } : {}
              const kopf = (
                <>
                  <td className="tw-end">{p.nummer ?? 'neu'}</td>
                  <td className="tw-cell-wrap">
                    {nurLesen ? p.bezeichnung : (
                      <input className="tw-input-cell" autoComplete="off" maxLength={200} data-spalte="bezeichnung" aria-label={`Bezeichnung, ${name}`} aria-invalid={f('bezeichnung') ? true : undefined} value={p.bezeichnung} onChange={(e) => setze(p.key, { bezeichnung: e.target.value })} />
                    )}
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
                        <td className="tw-end">{fest ? z.menge : <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="menge" aria-label={`Menge, ${ort2}`} aria-invalid={zf('menge')} value={z.menge} onChange={(e) => setzeMenge(p, z.key, { menge: e.target.value })} />}</td>
                        <td>{!nurLesen && p.art === 'Frei' && stamm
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
                          {nurLesen || !preise ? (g?.preis == null ? '–' : formatNumber(g.preis)) : (
                            <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="preis" aria-label={`Preis, ${ort2}`} aria-invalid={zf('preis')} value={z.preis ?? preiswert(g?.preis)}
                              onChange={(e) => setzeMenge(p, z.key, { preis: e.target.value, nachlass: '' })} onBlur={() => { if (z.preis !== null && !z.preis.trim()) setzeMenge(p, z.key, { preis: null }) }} />
                          )}
                        </td>
                        <td className="tw-end">{fest ? ZAHLEN.format(g?.preiseinheit ?? 1) : (
                          <Auswahlliste zelle eintraege={(stamm?.preiseinheiten ?? [1, 10, 100, 1000]).map((x) => ({ wert: String(x), text: ZAHLEN.format(x) }))} value={z.preiseinheit || String(g?.preiseinheit ?? 1)} data-spalte="preiseinheit" aria-label={`Preis je, ${ort2}`} aria-invalid={zf('preiseinheit')}
                            
                            onChange={(e) => setze(p.key, mitPreiseinheit(p, e.target.value, (x) => Number(x.preiseinheit) || gerechnet[p.mengen.indexOf(x)]?.preiseinheit || 1))} />
                        )}</td>
                        <td className="tw-end tw-nowrap"><strong>{g?.wert == null ? '–' : formatNumber(g.wert)}</strong></td>
                        <td className="tw-nowrap tw-end">{j === 0 ? aktionen : nurLesen ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Menge ${j + 1} entfernen, ${name}`} onClick={() => setze(p.key, { mengen: p.mengen.filter((x) => x.key !== z.key) })}>×</button>}</td>
                      </tr>
                    )
                  })}
                  {auf ? (
                    <tr>
                      <td />
                      <td colSpan={9}>
                        <div className="tw-va-mehr">
                          <label className="tw-label tw-va-text">Text im Angebot
                            {nurLesen ? <span className="tw-va-fest">{p.text || '–'}</span> : <textarea className="tw-input-cell" rows={3} maxLength={1000} aria-label={`Text im Angebot, ${name}`} aria-invalid={f('text') ? true : undefined} value={p.text} onChange={(e) => setze(p.key, { text: e.target.value })} />}
                          </label>
                          {englisch || p.bezeichnungEn ? angabe('bezeichnungEn', 'Bezeichnung englisch', 200) : null}
                          {p.art === 'Kalkulation' || p.art === 'Frei' ? angabe('lieferzeitAt', 'Lieferzeit (Arbeitstage)', 3) : null}
                          {p.art === 'Kalkulation' || p.art === 'Frei' ? (
                            <label className="tw-check tw-va-haken"><input type="checkbox" checked={p.beistellung} disabled={nurLesen} aria-label={`Kunde stellt Material bei, ${name}`} onChange={(e) => setze(p.key, { beistellung: e.target.checked })} />Kunde stellt Material bei (Lieferzeit ab dessen Eingang)</label>
                          ) : null}
                          {p.art === 'Einmalkosten' ? (
                            <label className="tw-label">Eigentum
                              {nurLesen ? <span className="tw-va-fest">{p.eigentum ? EIGENTUM[p.eigentum] : '–'}</span>
                                : <Auswahlliste zelle leer="keine Angabe" value={p.eigentum} aria-label={`Eigentum, ${name}`} eintraege={Object.entries(EIGENTUM).map(([wert, text]) => ({ wert, text }))} onChange={(e) => setze(p.key, { eigentum: e.target.value as Werkzeugeigentum | '' })} />}
                            </label>
                          ) : null}
                          {p.art === 'Einmalkosten' ? null : angabe('zeichnungsnummer', 'Zeichnung', 60, { fest: Boolean(gesichert?.artikel) })}
                          {p.art === 'Einmalkosten' ? null : angabe('index', 'Index', 60, { fest: Boolean(gesichert?.artikel) })}
                          {p.art === 'Einmalkosten' ? null : angabe('kundenSachnummer', 'Sachnummer des Kunden', 60)}
                          {p.art === 'Einmalkosten' ? null : angabe('werkstoff', 'Werkstoff', 120, vomArtikel)}
                          {p.art === 'Einmalkosten' ? null : angabe('oberflaeche', 'Oberfläche laut Zeichnung', 120, vomArtikel)}
                          {p.art === 'Einmalkosten' ? null : angabe('gewichtKg', 'Gewicht je Stück (kg)', 12, vomArtikel)}
                          {p.art !== 'Text' && (brauchtGrund || p.preisgrund || p.art === 'Frei') ? angabe('preisgrund', 'Preis kommt aus (nur intern)', 200, { hinweis: 'z. B. Schätzung, altes Angebot' }) : null}
                          {!nurLesen && (p.art === 'Frei' || p.art === 'Kalkulation') && p.mengen.length < MENGENZEILEN_MAX ? <button type="button" className="tw-btn" onClick={() => neueZeile(p)}>Menge hinzufügen</button> : null}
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
                  {gesichert?.neuer ? (
                    <tr><td /><td colSpan={9}><p className="tw-va-hinweis">Kalkulation {gesichert.kalkulation}: {gesichert.neuer.text}.{nurLesen ? null : <> <button type="button" className="tw-link" aria-label={`Neue Preise übernehmen, ${name}`} onClick={() => onNeueKalkulation(gesichert.id)}>Übernehmen</button></>}</p></td></tr>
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
          <button type="button" className="tw-btn" onClick={() => fuegeEin('Text')}>Textposition</button>
          <span className="tw-caption">F2: Text, Werkstoff, Oberfläche, Lieferzeit und weitere Mengen</span>
        </p>
      )}
    </div>
  )
}
