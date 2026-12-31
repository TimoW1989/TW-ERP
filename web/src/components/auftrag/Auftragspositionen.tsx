import { Fragment, useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import type { Feldfehler, ZeileFormular } from '../../lib/angebot'
import { brauchtGrund, gerechnet, liefert, neuePosition, preisabweichung, spaeterAlsWunsch, staffelhinweis, teileVon, terminVorbei, terminwert, unfertig, zusageort, type Auftrag, type Auftragsposition, type Einheit, type NeueArt, type PositionFormular, type Zusage, type Zusagen } from '../../lib/auftrag'
import { sucheArtikelMitVorartikeln } from '../../lib/auswahlsuche'
import { formatDate, isoDate } from '../../lib/datum'
import { formatNumber, parseNumber, preiswert } from '../../lib/format'
import { findArtikel } from '../../lib/material'
import { einheitenZu } from '../../lib/preise'
import { hrefFor } from '../../lib/router'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { Einheitenfeld, useWerkstoffe, Zuschnittfelder } from '../angebot/Zuschnittfelder'
import { Auswahlliste } from '../Auswahlliste'
import { Artikelzuordnung, Unterschiede, type OrdneZu } from './Artikelzuordnung'
import { Klaerungszeilen, type Klaeren, type Klaerungsrechte } from './Klaerungszeilen'
import { Teilfelder, Teilstand } from './Teillieferungen'

const ANGABEN = ['artikel', 'artikelgrund', 'bezeichnung', 'menge', 'einheit', 'art', 'preis', 'preiseinheit', 'preisgrund', 'wunschtermin', 'mindestabruf', 'index', 'bezeichnungEn', 'zeichnungsnummer', 'kundenSachnummer', 'bestellposition', 'text', 'werkstoff', 'oberflaeche', 'gewichtKg', 'lieferzeitAt', 'zeugnis', 'beistellung', 'sorte', 'farbe', 'rezyklat', 'einteilungen', 'laengeMm', 'breiteMm', 'staerkeMm', 'ausgangsdickeMm', 'dickentoleranzMm', 'masstoleranzMm', 'kante'] as const
/** Diese Felder stehen in der Zeile selbst oder gleich darunter, alle anderen in der aufgeklappten Fläche. */
const IN_DER_ZEILE: readonly string[] = ['artikel', 'artikelgrund', 'nachfolger', 'klaerung', 'bezeichnung', 'menge', 'einheit', 'art', 'preis', 'preiseinheit', 'preisgrund', 'wunschtermin', 'mindestabruf', 'einteilungen', 'termin']
const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const PREISEINHEITEN = [1, 10, 100, 1000]
const ZAHLEN = new Intl.NumberFormat('de-DE')
type Textfeld = 'index' | 'bezeichnungEn' | 'zeichnungsnummer' | 'kundenSachnummer' | 'bestellposition' | 'werkstoff' | 'oberflaeche' | 'gewichtKg' | 'lieferzeitAt' | 'zeugnis' | 'dickentoleranzMm'

/** Sprung aus „Offen vor der Bestätigung“ zum Feld; `folge` macht jeden Klick neu. */
export interface Feldsprung { position: number; feld: string; folge: number }

/** Positionen des Auftrags. Ware und Menge aus dem Angebot stehen fest; Preise und früheste Termine kommen vom Server (`stand`). */
export function Auftragspositionen({ positionen, stand, gesichert, gesendet, einheiten, fehler, nurLesen, preise, preisAendern, rechnet, zusagen, onZusage, sprung, onAendern, klaerung, sperre = false, onZuordnen, onAbweichung, kalkulation = false, titelId = 'card-vo-positionen', leertext = 'Noch keine Position.' }: {
  positionen: PositionFormular[]
  stand: Auftrag
  /** Zuletzt gesicherte Positionen, zum Vergleich nach einer geänderten Menge. */
  gesichert?: readonly Auftragsposition[]
  /** Schlüssel der Positionen, aus denen `stand` gerechnet ist. */
  gesendet: readonly number[]
  einheiten: readonly Einheit[]
  fehler: Feldfehler
  nurLesen: boolean
  /** Recht auf Preise; ohne fehlen die Spalten. */
  preise: boolean
  preisAendern: boolean
  rechnet: boolean
  zusagen: Zusagen
  /** Nur mit dem Recht, Termine zuzusagen, solange der Auftrag nicht bestätigt ist. */
  onZusage?: (ort: string, teil: Zusage) => void
  sprung?: Feldsprung | null
  onAendern: (f: (alt: PositionFormular[]) => PositionFormular[]) => void
  /** Solange der Auftrag erfasst ist: wer welche Punkte klärt. */
  klaerung?: { rechte: Klaerungsrechte; onKlaeren: Klaeren }
  sperre?: boolean
  /** Artikel zu einem gesicherten Teil ohne Artikel, auch durch die Arbeitsvorbereitung. */
  onZuordnen?: OrdneZu
  onAbweichung?: (position: number) => void
  /** Recht, die Kalkulation zu öffnen. */
  kalkulation?: boolean
  /** Überschrift, nach der die Tabelle heißt. */
  titelId?: string
  leertext?: string | null
}) {
  const altesPreisfeld = useRef<number | null>(null)
  const region = useRef<HTMLDivElement>(null)
  const [offen, setOffen] = useState<ReadonlySet<number>>(new Set())
  const [fokus, setFokus] = useState<{ zeile: number; spalte: string } | null>(null)
  const [umgerechnet, setUmgerechnet] = useState<Readonly<Record<number, string>>>({})
  const [gesprungen, setGesprungen] = useState<Feldsprung | null>(null)
  const werkstoffe = useWerkstoffe(!nurLesen && positionen.some((p) => p.art === 'Zuschnitt' && !p.fest))
  if (sprung && sprung !== gesprungen) {
    setGesprungen(sprung)
    const ziel = positionen.find((p) => p.nummer === sprung.position)
    if (ziel) {
      if (!IN_DER_ZEILE.includes(sprung.feld)) setOffen((alt) => new Set([...alt, ziel.key]))
      setFokus({ zeile: ziel.key, spalte: sprung.feld })
    }
  }
  useEffect(() => {
    if (fokus && region.current) fokussiere(feldInZeile(region.current, String(fokus.zeile), fokus.spalte))
  }, [fokus])

  const wandle = (key: number, tu: (alt: PositionFormular) => PositionFormular) => onAendern((alt) => alt.map((p) => (p.key === key ? tu(p) : p)))
  const setze = (key: number, teil: Partial<PositionFormular>) => wandle(key, (p) => ({ ...p, ...teil }))
  const merke = (key: number, text: string | null) => setUmgerechnet((alt) => ({ ...Object.fromEntries(Object.entries(alt).filter(([k]) => Number(k) !== key)), ...(text === null ? {} : { [key]: text }) }))
  const klappe = (key: number) => setOffen((alt) => { const neu = new Set(alt); if (!neu.delete(key)) neu.add(key); return neu })
  const fuegeEin = (art: NeueArt, nach?: number) => {
    const i = nach === undefined ? positionen.length - 1 : positionen.findIndex((p) => p.key === nach)
    const neu = neuePosition(art, positionen.slice(0, i + 1))
    onAendern((alt) => [...alt.slice(0, i + 1), neu, ...alt.slice(i + 1)])
    setFokus({ zeile: neu.key, spalte: art === 'Artikel' ? 'artikel' : art === 'Text' ? 'text' : art === 'Zuschnitt' ? 'werkstoff' : 'bezeichnung' })
  }
  const waehleArtikel = (p: PositionFormular, nummer: string) => {
    setze(p.key, { artikel: nummer, index: '', artikelgrund: '' })
    if (p.fest || !/^\S{3,}$/.test(nummer.trim())) return
    findArtikel(nummer.trim()).then((a) => {
      const einheit = a ? einheitenZu(a)[0] : undefined
      if (!a || !einheit) return
      wandle(p.key, (alt) => (alt.artikel === nummer ? { ...alt, einheit, bezeichnung: a.bezeichnung } : alt))
      merke(p.key, einheit !== p.einheit && p.menge.trim() ? `Dieser Artikel wird in ${einheiten.find((e) => e.kennung === einheit)?.text ?? einheit} verkauft; bitte die Menge prüfen.` : null)
    }, () => undefined)
  }

  const onTaste = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.defaultPrevented || !(e.target instanceof HTMLElement)) return
    const key = Number(e.target.closest<HTMLElement>('[data-zeile]')?.dataset.zeile)
    const i = positionen.findIndex((p) => p.key === key)
    if (i < 0) return
    if (e.key === 'F2') { e.preventDefault(); klappe(key); return }
    if (e.key === 'Insert' && !nurLesen && stand.art !== 'Abruf') { e.preventDefault(); e.stopPropagation(); fuegeEin('Artikel', key); return }
    const richtung = zeilenrichtung({ key: e.key, ctrlKey: e.ctrlKey, altKey: e.altKey, metaKey: e.metaKey, shiftKey: e.shiftKey, target: e.target })
    if (richtung === null || (e.target instanceof HTMLInputElement && e.target.type === 'date')) return
    e.preventDefault()
    const ziel = positionen[i + richtung]
    if (ziel && region.current) fokussiere(feldInZeile(region.current, String(ziel.key), e.target.dataset.spalte ?? 'menge'))
  }
  const auswahl = einheiten.map((e) => ({ wert: e.kennung, text: e.text, nachkommastellen: e.nachkommastellen }))
  const rahmen = stand.art === 'Rahmen'
  const breite = (preise ? 9 : 6) - (rahmen ? 1 : 0)
  const darunter = (key: string, inhalt: ReactNode) => <tr key={key}><td /><td colSpan={breite}>{inhalt}</td></tr>

  return (
    <div ref={region} onKeyDown={onTaste}>
      {positionen.length === 0 ? leertext ? <p className="tw-muted">{leertext}</p> : null : (
        <div className="tw-tabelle-region tw-va-region">
          <table className="tw-table tw-vo-zeilen" data-ohne-preise={preise ? undefined : true} aria-labelledby={titelId} aria-busy={rechnet || undefined}>
            <thead>
              <tr>
                <th scope="col" className="tw-end tw-vo-nr">Pos.</th><th scope="col">Artikel oder Bezeichnung</th><th scope="col" className="tw-end tw-vo-menge">Menge</th><th scope="col" className="tw-vo-einheit">Einheit</th>
                {preise ? <><th scope="col" className="tw-end tw-vo-preis">Preis {stand.waehrung}</th><th scope="col" className="tw-end tw-vo-je">je</th><th scope="col" className="tw-end tw-vo-wert">Wert {stand.waehrung}</th></> : null}
                {rahmen ? <th scope="col" className="tw-end tw-vo-datum">Je Abruf mindestens</th> : <><th scope="col" className="tw-vo-datum">Wunschtermin</th><th scope="col" className="tw-vo-datum">Versand am</th></>}<th scope="col" className="tw-vo-aktion"><span className="tw-visually-hidden">Aktionen</span></th>
              </tr>
            </thead>
            {positionen.map((p, i) => {
              const g = gerechnet(stand, gesendet, positionen, p)
              const nr = p.nummer ?? g?.nummer
              const name = p.nummer === null ? `neue Position ${i + 1}` : `Position ${p.nummer}`
              const ort = `positionen[${i}]`
              const f = (feld: string) => fehler[`${ort}.${feld}`]
              const falsch = (feld: string) => (f(feld) ? true : undefined)
              const texte = [...new Set(ANGABEN.flatMap((feld) => f(feld) ?? []))]
              const fest = nurLesen || p.fest
              const zuschnitt = p.art === 'Zuschnitt'
              const artikel = p.art === 'Artikel' || p.art === 'Fertigteil'
              const auf = offen.has(p.key) || ANGABEN.some((feld) => f(feld) && !IN_DER_ZEILE.includes(feld)) || (p.id === null && zuschnitt && !p.ausRahmen) || (p.art === 'Text' && !nurLesen && p.id === null)
              const vonHand = p.preis !== null
              const einheit = einheiten.find((e) => e.kennung === p.einheit)?.text ?? g?.einheitText ?? p.einheit
              const je = p.preiseinheit && vonHand && g?.fundpreis == null ? Number(p.preiseinheit) : (g?.preiseinheit ?? 1)
              const angabe = (feld: Textfeld, label: string, max: number, mehr: { hinweis?: string; fest?: boolean } = {}) => (
                <label className="tw-label">{label}
                  {nurLesen || mehr.fest ? <span className="tw-va-fest">{p[feld] || mehr.hinweis || '–'}</span> : (
                    <input className="tw-input-cell" autoComplete="off" maxLength={max} data-spalte={feld} inputMode={feld === 'lieferzeitAt' ? 'numeric' : feld === 'gewichtKg' ? 'decimal' : undefined} aria-label={`${label}, ${name}`} placeholder={mehr.hinweis} aria-invalid={falsch(feld)}
                      value={p[feld]} onChange={(e) => setze(p.key, { [feld]: e.target.value })} />
                  )}
                </label>
              )
              const herkunft = [
                artikel && p.artikel && (p.bezeichnung || g?.bezeichnung) && !fest ? (g?.bezeichnung ?? p.bezeichnung) : null, artikel && fest ? p.artikel || 'noch ohne Artikel' : null, g?.artikelgrund ? null : [g?.zeichnungsnummer ?? p.zeichnungsnummer, (g?.index ?? p.index) ? `Index ${g?.index ?? p.index}` : null].filter(Boolean).join(' '),
                p.art === 'Einmalkosten' ? `einmalig${g?.zuPosition ? ` zu Position ${g.zuPosition}` : ''}` : null, zuschnitt ? [p.werkstoff, p.sorte, p.farbe].filter(Boolean).join(' ') : null,
                zuschnitt && p.laengeMm && p.breiteMm ? `${p.laengeMm} × ${p.breiteMm} × ${p.staerkeMm || p.ausgangsdickeMm || '…'} mm` : null, p.bestellposition ? `Bestellposition ${p.bestellposition}` : null,
              ].filter(Boolean).join(' · ')
              const verweise = [
                ...(g?.artikel ? [{ text: g.zeichnungsnummer ? 'Artikel und Zeichnung' : 'Artikel', nummer: ` ${g.artikel}`, href: hrefFor({ page: 'artikel', nummer: g.artikel, nurAnzeigen: true }) }] : []),
                ...(kalkulation && g?.kalkulation ? [{ text: `Kalkulation ${g.kalkulation}/${g.kalkulationsversion ?? 1}`, nummer: '', href: hrefFor({ page: 'kalkulation-bearbeiten', nummer: g.kalkulation, version: g.kalkulationsversion ?? undefined }) }] : []),
              ]
              const zeileFuerEinheit: ZeileFormular = { key: p.key, id: null, menge: p.menge, einheit: p.einheit, preiseinheit: '', nachlass: '', preis: p.preis }
              const ort1 = p.nummer === null ? null : zusageort(p.nummer, g?.einteilung?.nummer)
              const z = ort1 === null ? undefined : zusagen[ort1]
              const geteilt = Boolean(p.teile && p.teile.length > 1)
              const weitere = onZusage && g ? teileVon(g).slice(1) : []
              const grund = g && brauchtGrund(g, z)
              const spaeter = g && !grund && spaeterAlsWunsch(g, z)
              const ordnetZu = onZuordnen && g?.ohneArtikel && !(artikel && !fest) && p.id !== null && p.nummer !== null
              const abweichungen = p.nummer === null ? 0 : stand.abweichungen.filter((x) => x.position === p.nummer).length
              return (
                <tbody key={p.key}>
                  <tr data-zeile={p.key}>
                    <td className="tw-end">{nr ?? 'neu'}</td>
                    <td className="tw-cell-wrap">
                      {artikel && !fest ? <Auswahlliste zelle freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} data-spalte="artikel" value={p.artikel} maxLength={40} placeholder="Artikelnummer oder Suchwort" keineTreffer="Kein Artikel gefunden." aria-label={`Artikel, ${name}`} aria-invalid={falsch('artikel')} onChange={(e) => waehleArtikel(p, e.target.value)} />
                        : fest || p.art === 'Text' ? (p.art === 'Text' ? 'Text' : p.bezeichnung)
                        : <input className="tw-input-cell" autoComplete="off" maxLength={200} data-spalte="bezeichnung" aria-label={`Bezeichnung, ${name}`} aria-invalid={falsch('bezeichnung')} placeholder={zuschnitt ? 'Zuschnitt aus Platte' : 'Bezeichnung'} value={p.bezeichnung} onChange={(e) => setze(p.key, { bezeichnung: e.target.value })} />}
                      {herkunft || verweise.length > 0 ? (
                        <span className="tw-caption tw-va-herkunft">{herkunft}{verweise.map((v, i) => <Fragment key={v.text}>{herkunft || i > 0 ? ' · ' : null}<a className="tw-link" aria-label={`${v.text}${v.nummer}, ${name}`} href={v.href}>{v.text}</a></Fragment>)}</span>
                      ) : null}
                      {abweichungen > 0 ? <span className="tw-caption tw-va-abweichung tw-vo-wer">{abweichungen === 1 ? '1 Abweichung von der Bestellung' : `${abweichungen} Abweichungen von der Bestellung`}</span> : null}
                      {g?.halt ? <span className="tw-caption tw-va-abweichung tw-vo-wer">{`Halt: ${g.haltgrund ?? ''}`}</span> : null}
                      {g?.status === 'Storniert' ? <span className="tw-caption tw-va-abweichung tw-vo-wer">{`Storniert${g.stornogrund ? `: ${g.stornogrund}` : ''}`}</span> : null}
                      {g && nurLesen ? <Teilstand p={g} /> : null}
                    </td>
                    {p.art === 'Text' ? <td colSpan={breite - 2} className="tw-cell-wrap tw-va-textzelle">{p.text}</td> : (
                      <>
                        <td className="tw-end">{(fest && (nurLesen || !p.ausRahmen)) || p.art === 'Einmalkosten' ? p.menge : <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="menge" aria-label={`Menge, ${name}`} aria-invalid={falsch('menge')} value={p.menge} onChange={(e) => { setze(p.key, { menge: e.target.value }); if (p.key in umgerechnet) merke(p.key, null) }} />}</td>
                        <td>{fest || zuschnitt || p.art === 'Einmalkosten' ? einheit
                          : artikel ? <Einheitenfeld artikel={p.artikel} z={zeileFuerEinheit} einheiten={auswahl} name={name} falsch={falsch('einheit')} onAendern={({ menge, einheit: neu, preis }) => setze(p.key, { ...(menge === undefined ? {} : { menge }), ...(neu === undefined ? {} : { einheit: neu }), ...(preis === undefined ? {} : { preis }) })} onHinweis={(t) => merke(p.key, t)} />
                          : <Auswahlliste zelle eintraege={auswahl} value={p.einheit} data-spalte="einheit" aria-label={`Einheit, ${name}`} aria-invalid={falsch('einheit')} onChange={(e) => setze(p.key, { einheit: e.target.value })} />}</td>
                        {preise ? (
                          <>
                            <td className="tw-end">{nurLesen || !preisAendern || p.ausRahmen || (!g && unfertig(p)) ? (g?.preis == null ? '–' : formatNumber(g.preis)) : (
                              <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="preis" aria-label={`Preis, ${name}`} aria-invalid={falsch('preis')} value={p.preis ?? preiswert(g?.preis)} onFocus={() => { altesPreisfeld.current = p.key }}
                                onChange={(e) => {
                                  // Der Grund gehört zum alten Preis; der neue braucht seinen eigenen.
                                  const erste = altesPreisfeld.current === p.key
                                  altesPreisfeld.current = null
                                  setze(p.key, { preis: e.target.value, ...(erste ? { preisgrund: '' } : {}) })
                                }}
                                onBlur={() => { if (p.preis !== null && (!p.preis.trim() || (g?.fundpreis != null && parseNumber(p.preis) === g.fundpreis))) setze(p.key, { preis: null }) }} />
                            )}</td>
                            <td className="tw-end">{!nurLesen && preisAendern && vonHand && g?.fundpreis == null
                              ? <Auswahlliste zelle eintraege={PREISEINHEITEN.map((x) => ({ wert: String(x), text: ZAHLEN.format(x) }))} value={p.preiseinheit || '1'} data-spalte="preiseinheit" aria-label={`Preis je, ${name}`} aria-invalid={falsch('preiseinheit')} onChange={(e) => setze(p.key, { preiseinheit: e.target.value })} />
                              : ZAHLEN.format(je)}</td>
                            <td className="tw-end tw-nowrap">{g?.wert == null || g.status === 'Storniert' ? '–' : <strong>{formatNumber(g.wert)}</strong>}</td>
                          </>
                        ) : null}
                        {rahmen ? <td className="tw-end">{!liefert(p.art) ? null : nurLesen ? (p.mindestabruf || '–')
                          : <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte="mindestabruf" aria-label={`Mindestabrufmenge, ${name}`} aria-invalid={falsch('mindestabruf')} value={p.mindestabruf} onChange={(e) => setze(p.key, { mindestabruf: e.target.value })} />}</td> : <>
                        <td data-tag>{!liefert(p.art) ? null : geteilt ? <span className="tw-caption">je Teillieferung</span> : nurLesen ? (p.wunschtermin ? formatDate(p.wunschtermin) : '–')
                          : <input type="date" className="tw-input-cell" data-spalte="wunschtermin" aria-label={`Wunschtermin, ${name}`} aria-invalid={falsch('wunschtermin')} value={p.wunschtermin} onChange={(e) => setze(p.key, { wunschtermin: e.target.value })} />}</td>
                        <td data-tag>{g ? <Versandtermin p={g} name={name} z={z} erfasst={stand.status === 'Erfasst'} onZusage={onZusage && ort1 !== null ? (teil) => onZusage(ort1 ?? '', teil) : undefined} /> : null}</td>
                        </>}
                      </>
                    )}
                    <td className="tw-nowrap tw-end">
                      <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={auf} aria-label={`${auf ? 'Weniger' : 'Mehr'} Angaben, ${name}`} onClick={() => klappe(p.key)}>{auf ? 'Weniger' : 'Mehr'}</button>
                      {onAbweichung && p.nummer !== null && p.art !== 'Text' ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Bestellung weicht ab, ${name}`} title="Bestellung weicht ab" onClick={() => onAbweichung(p.nummer ?? 0)}>≠</button> : null}
                      {nurLesen || p.ausRahmen ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${name} entfernen`} onClick={() => onAendern((alt) => alt.filter((x) => x.key !== p.key))}>×</button>}
                    </td>
                  </tr>
                  {umgerechnet[p.key] ? darunter('umgerechnet', <p className="tw-va-hinweis" role="status">{umgerechnet[p.key]}</p>) : null}
                  {g?.herkunft && !vonHand ? darunter('herkunft', <p className="tw-caption tw-va-belegzeilen">{`Preis: ${g.herkunft}`}</p>) : null}
                  {preise && vonHand && p.art !== 'Text' && p.art !== 'Einmalkosten' ? (
                    <tr data-zeile={p.key}><td /><td colSpan={breite}>
                      <div className="tw-vo-grund">
                        {nurLesen ? <span className="tw-caption">{`Preis von Hand${p.preisgrund ? `: ${p.preisgrund}` : ''}`}</span>
                          : <label className="tw-label">Grund für den Preis von Hand (nur intern)<input className="tw-input-cell" autoComplete="off" maxLength={200} data-spalte="preisgrund" aria-label={`Grund für den Preis, ${name}`} aria-invalid={falsch('preisgrund')} value={p.preisgrund} onChange={(e) => setze(p.key, { preisgrund: e.target.value })} /></label>}
                        {g && preisabweichung(g) ? <span className="tw-va-abweichung">{preisabweichung(g)}</span> : null}
                        {!nurLesen && g?.fundpreis != null ? <button type="button" className="tw-link" aria-label={`Gefundenen Preis ${formatNumber(g.fundpreis)} nehmen, ${name}`} onClick={() => setze(p.key, { preis: null, preisgrund: '' })}>{`Gefundenen Preis ${formatNumber(g.fundpreis)} nehmen`}</button> : null}
                      </div>
                    </td></tr>
                  ) : null}
                  {preise && g && staffelhinweis(gesichert?.find((x) => x.nummer === p.nummer), g) ? darunter('staffel', <p className="tw-va-hinweis" role="status">{staffelhinweis(gesichert?.find((x) => x.nummer === p.nummer), g)}</p>) : null}
                  {g?.keinPreis && !vonHand ? darunter('keinPreis', <p className="tw-va-hinweis">{g.keinPreis}</p>) : null}
                  {(g?.preishinweise ?? []).map((h) => darunter(h, <p className="tw-caption tw-va-belegzeilen">{h}</p>))}
                  {g?.einteilung?.hinweis ? darunter('termin', <p className="tw-va-hinweis">{g.einteilung.hinweis}</p>) : null}
                  {g?.einteilung?.vermerk && !(onZusage && (grund || spaeter)) ? darunter('vermerk', <p className="tw-va-hinweis">{`Hinweis der Arbeitsvorbereitung: ${g.einteilung.vermerk}`}</p>) : null}
                  {geteilt && !nurLesen ? <tr data-zeile={p.key} key="teile"><td /><td colSpan={breite}><Teilfelder teile={p.teile} menge={p.menge} wunschtermin={p.wunschtermin} einheit={einheit} name={name} falsch={falsch('einteilungen')} onAendern={(teile) => setze(p.key, { teile })} /></td></tr> : null}
                  {weitere.length > 0 && g && p.nummer !== null ? darunter('zusagen', (
                    <div className="tw-vo-grund">
                      {weitere.map((t) => {
                        const ortT = zusageort(p.nummer ?? 0, t.nummer)
                        return <label key={t.nummer} className="tw-label tw-vo-tage">{`Versand ${formatNumber(t.menge, 6).replace(/,?0+$/, '')} ${einheit}`}<input type="date" className="tw-input-cell" aria-label={`Versandtermin ${t.nummer}. Teillieferung, ${name}`} value={terminwert({ ...g, einteilung: t }, zusagen[ortT])} onChange={(e) => onZusage?.(ortT, { termin: e.target.value })} /></label>
                      })}
                    </div>
                  )) : null}
                  {ordnetZu && !p.artikel && g ? <tr data-zeile={p.key} key="zuordnung"><td /><td colSpan={breite}><Artikelzuordnung auftrag={stand.nummer} p={g} name={name} sperre={sperre} onZuordnen={onZuordnen} /></td></tr> : null}
                  {!ordnetZu && !nurLesen && g && p.artikel && g.artikelunterschiede.length > 0 ? (
                    <tr data-zeile={p.key}><td /><td colSpan={breite}>
                      <Unterschiede artikel={p.artikel} unterschiede={g.artikelunterschiede} />
                      <div className="tw-vo-grund"><label className="tw-label">Grund, warum dieser Artikel richtig ist<input className="tw-input-cell" autoComplete="off" maxLength={200} data-spalte="artikelgrund" aria-label={`Grund für den abweichenden Artikel, ${name}`} aria-invalid={falsch('artikelgrund')} value={p.artikelgrund} onChange={(e) => setze(p.key, { artikelgrund: e.target.value })} /></label></div>
                    </td></tr>
                  ) : null}
                  {g?.nachfolger ? darunter('nachfolger', <p className="tw-va-hinweis">{`Artikel ${g.artikel ?? ''} ist durch ${g.nachfolger} ersetzt. `}{onZuordnen && p.nummer !== null ? <button type="button" className="tw-link" data-spalte="nachfolger" disabled={sperre} onClick={() => void onZuordnen(p.nummer ?? 0, g.nachfolger ?? '', null)}>{`Auf ${g.nachfolger} umstellen`}</button> : null}</p>) : null}
                  {g && p.nummer !== null && (g.klaerung.length > 0 || (auf && klaerung?.rechte.av && liefert(p.art))) ? (
                    <tr data-zeile={p.key}><td /><td colSpan={breite}><Klaerungszeilen p={g} name={name} rechte={klaerung?.rechte ?? { av: false, vertrieb: false }} offen={auf} sperre={sperre} onKlaeren={klaerung?.onKlaeren} /></td></tr>
                  ) : null}
                  {onZusage && g && p.nummer !== null && (grund || spaeter || (g.beistellung && !g.materialeingang)) ? (
                    <tr data-zeile={p.key}><td /><td colSpan={breite}>
                      <div className="tw-vo-grund">
                        {g.beistellung && !g.materialeingang ? <label className="tw-label">Material des Kunden ist da seit<input type="date" className="tw-input-cell" max={isoDate(new Date())} data-spalte="materialeingang" aria-label={`Materialeingang, ${name}`} value={z?.materialeingang ?? ''} onChange={(e) => onZusage(ort1 ?? '', { materialeingang: e.target.value })} /></label> : null}
                        {grund ? <label className="tw-label">{`Früher als ${formatDate(g.einteilung?.fruehester ?? '')}: Grund`}<input className="tw-input-cell" maxLength={200} autoComplete="off" data-spalte="termingrund" aria-label={`Grund für den frühen Termin, ${name}`} value={z?.grund ?? ''} onChange={(e) => onZusage(ort1 ?? '', { grund: e.target.value })} /></label> : null}
                        {spaeter ? <label className="tw-label">{`Später als gewünscht (${formatDate(g.einteilung?.wunschtermin ?? '')}): Grund oder Hinweis an den Vertrieb`}<input className="tw-input-cell" maxLength={200} autoComplete="off" data-spalte="termingrund" aria-label={`Hinweis an den Vertrieb zum Termin, ${name}`} value={z?.grund ?? g.einteilung?.vermerk ?? ''} onChange={(e) => onZusage(ort1 ?? '', { grund: e.target.value })} /></label> : null}
                      </div>
                    </td></tr>
                  ) : null}
                  {auf ? (
                    <tr data-zeile={p.key}>
                      <td />
                      <td colSpan={breite}>
                        <div className="tw-va-mehr">
                          {zuschnitt && !fest ? <Zuschnittfelder p={p} name={name} ort={ort} fehler={fehler} werkstoffe={werkstoffe} onAendern={(teil) => setze(p.key, teil)} /> : null}
                          <label className="tw-label tw-va-text">Text in der Auftragsbestätigung
                            {nurLesen ? <span className="tw-va-fest">{p.text || '–'}</span> : <textarea className="tw-input-cell" rows={3} maxLength={1000} data-spalte="text" aria-label={`Text in der Auftragsbestätigung, ${name}`} aria-invalid={falsch('text')} value={p.text} onChange={(e) => setze(p.key, { text: e.target.value })} />}
                          </label>
                          {p.art === 'Text' ? null : (
                            <>
                              {!nurLesen && p.id === null && p.art === 'Frei' && p.zeichnungsnummer.trim() ? (
                                <div className="tw-label">Artikel zuordnen
                                  <Auswahlliste zelle freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} data-spalte="artikel" value={p.artikel} maxLength={40} placeholder="Artikelnummer" keineTreffer="Kein Artikel gefunden." aria-label={`Artikel, ${name}`} aria-invalid={falsch('artikel')} onChange={(e) => setze(p.key, { artikel: e.target.value, artikelgrund: '' })} />
                                </div>
                              ) : null}
                              {angabe('bestellposition', 'Position in der Bestellung', 60)}
                              {artikel ? angabe('index', 'Index', 60, { fest: p.fest, hinweis: g?.index ?? undefined }) : null}
                              {p.art === 'Frei' ? angabe('zeichnungsnummer', 'Zeichnung', 60, { fest: p.fest }) : null}
                              {p.art === 'Einmalkosten' ? null : angabe('kundenSachnummer', 'Sachnummer des Kunden', 60, { fest: p.fest })}
                              {stand.sprache === 'en' || p.bezeichnungEn ? angabe('bezeichnungEn', 'Bezeichnung englisch', 200, { fest: p.fest }) : null}
                              {p.art === 'Frei' ? angabe('werkstoff', 'Werkstoff', 120, { fest: p.fest }) : null}
                              {p.art === 'Frei' ? angabe('oberflaeche', 'Oberfläche', 120, { fest: p.fest }) : null}
                              {p.art === 'Frei' ? angabe('gewichtKg', 'Gewicht je Stück (kg)', 12, { fest: p.fest }) : null}
                              {p.art === 'Artikel' && p.dickentoleranzMm ? angabe('dickentoleranzMm', 'Dickentoleranz (mm)', 16, { fest: p.fest }) : null}
                              {liefert(p.art) ? angabe('lieferzeitAt', 'Lieferzeit (Arbeitstage)', 3, { hinweis: g?.lieferzeitAt != null ? `${g.lieferzeitAt} (Vorschlag)` : g?.lieferzeitVorgabe != null ? `${g.lieferzeitVorgabe} (Vorgabe)` : undefined }) : null}
                              {liefert(p.art) ? angabe('zeugnis', 'Zeugnis', 100) : null}
                              {liefert(p.art) && !nurLesen && !geteilt && !rahmen ? <Teilfelder teile={p.teile} menge={p.menge} wunschtermin={p.wunschtermin} einheit={einheit} name={name} onAendern={(teile) => setze(p.key, { teile })} /> : null}
                              {p.art === 'Fertigteil' || p.art === 'Artikel' || p.art === 'Frei' ? <label className="tw-check tw-va-haken"><input type="checkbox" checked={p.beistellung} disabled={fest} aria-label={`Kunde stellt Material bei, ${name}`} onChange={(e) => setze(p.key, { beistellung: e.target.checked })} />Kunde stellt Material bei (Lieferzeit ab dessen Eingang)</label> : null}
                            </>
                          )}
                        </div>
                      </td>
                    </tr>
                  ) : null}
                  {auf && g && g.angaben.length > 0 ? darunter('angaben', <p className="tw-caption tw-va-belegzeilen">{`In der Auftragsbestätigung: ${g.angaben.join(' | ')}`}</p>) : null}
                  {texte.length > 0 ? darunter('fehler', <p className="tw-msg tw-msg-error" role="alert">{texte.join(' ')}</p>) : null}
                </tbody>
              )
            })}
          </table>
        </div>
      )}
      {nurLesen ? null : (
        <p className="tw-vk-neu">
          {stand.art === 'Abruf' ? null : <button type="button" className="tw-btn" onClick={() => fuegeEin('Artikel')}>Artikel <span className="tw-btn-key" aria-hidden="true">Einfg</span></button>}
          {stand.art === 'Abruf' ? null : <button type="button" className="tw-btn" onClick={() => fuegeEin('Zuschnitt')}>Zuschnitt</button>}
          {preisAendern && stand.art !== 'Abruf' ? <button type="button" className="tw-btn" onClick={() => fuegeEin('Frei')}>Freie Position</button> : null}
          <button type="button" className="tw-btn" onClick={() => fuegeEin('Text')}>Textposition</button>
          <span className="tw-caption">F2: Text, Bestellposition, Index, Lieferzeit und Zeugnis{onAbweichung ? ' · ≠: Bestellung weicht ab' : ''}</span>
        </p>
      )}
    </div>
  )
}

/** Zugesagter Versandtag, für die Arbeitsvorbereitung ein Feld mit dem Vorschlag, sonst wer ihn noch zusagt. */
function Versandtermin({ p, name, z, erfasst, onZusage }: { p: Auftragsposition; name: string; z: Zusage | undefined; erfasst: boolean; onZusage?: (teil: Zusage) => void }) {
  const t = p.einteilung
  if (!t) return null
  const zugesagt = t.bestaetigterTermin
  const vorher = !zugesagt && t.hinfaellig ? <span className="tw-caption tw-va-abweichung tw-vo-wer">{`Zusage ${formatDate(t.hinfaellig)} gilt nicht mehr`}</span> : null
  const wer = zugesagt ? null : t.selbst ? 'mit der Bestätigung' : p.beistellung && !p.materialeingang ? 'nach Materialeingang' : 'noch nicht zugesagt'
  if (erfasst && onZusage) {
    return (
      <>
        <input type="date" className="tw-input-cell" data-spalte="termin" aria-label={`Versandtermin, ${name}`} value={terminwert(p, z)} onChange={(e) => onZusage({ termin: e.target.value })} />
        <span className="tw-caption tw-vo-wer">{terminVorbei(p) && !z?.termin ? 'war zugesagt, ist vorbei' : zugesagt ? 'zugesagt' : wer}{t.fruehester ? `, frühestens ${formatDate(t.fruehester)}` : ''}</span>
        {vorher}
      </>
    )
  }
  const tag = zugesagt ?? (t.selbst ? t.vorschlag : null)
  return (
    <>
      {tag ? <span>{formatDate(tag)}</span> : null}
      {wer ? <span className="tw-caption tw-vo-wer">{wer}{!tag && t.vorschlag ? `, frühestens ${formatDate(t.fruehester ?? t.vorschlag)}` : ''}</span> : null}
      {vorher}
    </>
  )
}
