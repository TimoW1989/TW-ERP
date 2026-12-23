import { useEffect, useRef, useState } from 'react'
import type { Werkstoff } from '../../lib/material'
import { OBERFLAECHE } from '../../lib/material'
import { BASISWAHL, dickeText, PREISBASIS, type Feldfehler, type Preisbasis, type ZeileFormular } from '../../lib/preise'
import { aendereReihe, aendereSpalte, ausZwischenablage, matrixrahmen, mehrdeutige, reihenschluessel, setzeBlock, setzeZelle, spaltenschluessel, zelle, type Matrixrahmen, type Matrixreihe, type Matrixspalte } from '../../lib/preismatrix'
import { feldInZeile, fokussiere, zeilenrichtung } from '../../lib/tabellentasten'
import { parseNumber, zahlmeldung } from '../../lib/format'
import { Auswahlliste } from '../Auswahlliste'
import { Staffeleingabe } from './Staffeleingabe'

const zahl = (t: string) => (t.trim() ? parseNumber(t) : null)
const spaltentext = (s: Matrixspalte) => dickeText(zahl(s.von), zahl(s.bis))
const reihentext = (r: Matrixreihe) => [r.werkstoff, r.sorte, r.farbe, r.oberflaeche ? (OBERFLAECHE[r.oberflaeche] ?? r.oberflaeche) : null].filter(Boolean).join(' ')
const zusatz = (r: Matrixreihe) => [r.form === 'Platte' ? null : r.form, r.farbe, r.oberflaeche ? (OBERFLAECHE[r.oberflaeche] ?? r.oberflaeche) : null, r.preismenge.trim() && r.preismenge.trim() !== '1' ? `je ${r.preismenge} ${PREISBASIS[r.basis]}` : null].filter(Boolean).join(' · ')

/** Preisgruppen als Matrix zum Lesen; Artikelpreise zeigt die Seite darunter als Tabelle. */
export function Preismatrixansicht({ zeilen, waehrung }: { zeilen: readonly ZeileFormular[]; waehrung: string }) {
  const { reihen, spalten } = matrixrahmen(zeilen)
  if (reihen.length === 0) return <p className="tw-muted">Keine Preisgruppen.</p>
  return (
    <div className="tw-tabelle-region">
      <table className="tw-table tw-vk-matrix" aria-label={`Preise nach Material und Dicke in ${waehrung}`}>
        <thead><tr><th scope="col">Material</th><th scope="col">je</th>{spalten.map((s) => <th key={spaltenschluessel(s)} scope="col" className="tw-end">{spaltentext(s)}</th>)}</tr></thead>
        <tbody>
          {reihen.map((r) => (
            <tr key={reihenschluessel(r)}>
              <th scope="row">{r.werkstoff} {r.sorte}{zusatz(r) ? <span className="tw-caption">{zusatz(r)}</span> : null}</th>
              <td>{PREISBASIS[r.basis]}</td>
              {spalten.map((s) => {
                const z = zelle(zeilen, r, s)
                return (
                  <td key={spaltenschluessel(s)} className="tw-end">
                    {z ? z.staffel.map((x, i) => <div key={x.key} className="tw-nowrap">{i === 0 ? null : <span className="tw-muted">ab {x.ab} {PREISBASIS[z.basis]}: </span>}{x.preis}</div>) : <span className="tw-muted">–</span>}
                    {z?.mindestpreis ? <div className="tw-caption tw-nowrap">mind. {z.mindestpreis}</div> : null}
                  </td>
                )
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/**
 * Preisgruppen als Matrix bearbeiten: Pfeile und Enter führen von Zelle zu Zelle, F2 öffnet Staffel und Mindestpreis der Zelle, Einfügen übernimmt einen Block aus
 * einem Tabellenprogramm. Eine geleerte Zelle hat keinen Preis.
 */
export function Preismatrix({ zeilen, fehler, waehrung, basis, werkstoffe, onAendern }: {
  zeilen: ZeileFormular[]
  fehler: Feldfehler
  waehrung: string
  basis: Preisbasis
  werkstoffe: readonly Werkstoff[]
  onAendern: (f: (alt: ZeileFormular[]) => ZeileFormular[]) => void
}) {
  // Alles, was einmal zu sehen war, bleibt stehen: Eine geleerte Zelle nimmt ihre Reihe nicht mit.
  const [dazu, setDazu] = useState<Matrixrahmen>(() => matrixrahmen(zeilen))
  const [neu, setNeu] = useState<Matrixreihe | null>(null)
  const [neueDicke, setNeueDicke] = useState<Matrixspalte>({ von: '', bis: '' })
  const [offen, setOffen] = useState<{ r: string; s: string } | null>(null)
  const [hinweis, setHinweis] = useState<string | null>(null)
  const [fokus, setFokus] = useState<{ zeile: string; spalte: string } | null>(null)
  const geleert = useRef(new Map<string, ZeileFormular>())
  const region = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (fokus && region.current) fokussiere(feldInZeile(region.current, fokus.zeile, fokus.spalte))
  }, [fokus])

  const rahmen = matrixrahmen(zeilen, dazu)
  const { reihen, spalten } = rahmen
  const merke = (teil: Partial<Matrixrahmen>) => setDazu({ ...rahmen, ...teil })
  const schreibe = (r: Matrixreihe, s: Matrixspalte, preis: string) => {
    const k = `${reihenschluessel(r)}#${spaltenschluessel(s)}`
    const da = zelle(zeilen, r, s)
    if (da && !preis.trim()) geleert.current.set(k, da)
    const vorher = geleert.current.get(k)
    merke({})
    onAendern((alt) => setzeZelle(alt, r, s, preis, vorher))
  }
  const setzeReihe = (alt: Matrixreihe, teil: Partial<Matrixreihe>) => {
    const ziel = { ...alt, ...teil }
    if (reihen.some((r) => r !== alt && reihenschluessel(r) === reihenschluessel(ziel))) { setHinweis(`${reihentext(ziel)} je ${PREISBASIS[ziel.basis]} gibt es schon.`); return }
    setHinweis(null)
    geleert.current.clear()
    merke({ reihen: reihen.map((r) => (r === alt ? ziel : r)) })
    onAendern((z) => aendereReihe(z, alt, ziel))
  }
  const setzeSpalte = (alt: Matrixspalte, ziel: Matrixspalte): boolean => {
    if (spaltenschluessel(ziel) === spaltenschluessel(alt)) return true
    if (spalten.some((s) => s !== alt && spaltenschluessel(s) === spaltenschluessel(ziel))) { setHinweis(`Die Dicke ${spaltentext(ziel)} gibt es schon.`); return false }
    setHinweis(null)
    geleert.current.clear()
    merke({ spalten: spalten.map((s) => (s === alt ? ziel : s)) })
    onAendern((z) => aendereSpalte(z, alt, ziel))
    return true
  }
  const neueSpalte = () => {
    if (!neueDicke.von.trim() && !neueDicke.bis.trim()) { setHinweis('Für eine neue Spalte Dicke von oder bis angeben.'); return }
    if (spalten.some((s) => spaltenschluessel(s) === spaltenschluessel(neueDicke))) { setHinweis(`Die Dicke ${spaltentext(neueDicke)} gibt es schon.`); return }
    setHinweis(null)
    merke({ spalten: [...spalten, neueDicke] })
    if (reihen[0]) setFokus({ zeile: reihenschluessel(reihen[0]), spalte: spaltenschluessel(neueDicke) })
    setNeueDicke({ von: '', bis: '' })
  }
  const fuegeReiheAn = (r: Matrixreihe) => {
    if (reihen.some((x) => reihenschluessel(x) === reihenschluessel(r))) { setHinweis(`${reihentext(r)} je ${PREISBASIS[r.basis]} gibt es schon.`); return }
    setHinweis(null)
    merke({ reihen: [...reihen, r] })
    setNeu(null)
    if (spalten[0]) setFokus({ zeile: reihenschluessel(r), spalte: spaltenschluessel(spalten[0]) })
  }

  const onTaste = (e: React.KeyboardEvent<HTMLDivElement>) => {
    const feld = e.target
    if (e.defaultPrevented || !(feld instanceof HTMLInputElement) || !feld.dataset.zelle) return
    const [i = 0, j = 0] = feld.dataset.zelle.split(',').map(Number)
    const gehe = (a: number, b: number) => {
      const [r, s] = [reihen[a], spalten[b]]
      if (!r || !s || !region.current) return
      e.preventDefault()
      fokussiere(feldInZeile(region.current, reihenschluessel(r), spaltenschluessel(s)))
    }
    if (e.key === 'F2') {
      const [r, s] = [reihen[i], spalten[j]]
      e.preventDefault()
      if (r && s && zelle(zeilen, r, s)) oeffne(r, s)
      else setHinweis('Zuerst den Preis eintragen, dann mit F2 Staffel und Mindestpreis.')
      return
    }
    const richtung = zeilenrichtung({ key: e.key, ctrlKey: e.ctrlKey, altKey: e.altKey, metaKey: e.metaKey, shiftKey: e.shiftKey, target: feld })
    if (richtung !== null) { e.preventDefault(); gehe(i + richtung, j); return }
    if (e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return
    const alles = feld.selectionStart === 0 && feld.selectionEnd === feld.value.length
    if (e.key === 'ArrowLeft' && (alles || feld.selectionEnd === 0)) gehe(i, j - 1)
    if (e.key === 'ArrowRight' && (alles || feld.selectionStart === feld.value.length)) gehe(i, j + 1)
  }
  const onEinfuegen = (e: React.ClipboardEvent<HTMLDivElement>) => {
    if (!(e.target instanceof HTMLInputElement) || !e.target.dataset.zelle) return
    const block = ausZwischenablage(e.clipboardData.getData('text/plain'))
    if (!block) return
    e.preventDefault()
    const [i = 0, j = 0] = e.target.dataset.zelle.split(',').map(Number)
    const { ausserhalb } = setzeBlock(zeilen, rahmen, i, j, block)
    merke({})
    onAendern((alt) => setzeBlock(alt, rahmen, i, j, block).zeilen)
    const [unklar] = mehrdeutige(block)
    const falsch = block.flat().find((t) => t && Number.isNaN(parseNumber(t)))
    setHinweis([
      ausserhalb > 0 ? `${ausserhalb} ${ausserhalb === 1 ? 'Wert passte' : 'Werte passten'} nicht in die Matrix; zuerst Materialien und Dicken anlegen.` : null,
      unklar ? `Bitte prüfen: „${unklar}“ zählt als ${unklar.replace('.', '')}, nicht als ${unklar.replace('.', ',')}.` : null,
      falsch ? `„${falsch}“: ${zahlmeldung(falsch, 'keine Zahl.')}` : null,
    ].filter(Boolean).join(' ') || null)
  }
  const oeffne = (r: Matrixreihe, s: Matrixspalte) => setOffen({ r: reihenschluessel(r), s: spaltenschluessel(s) })

  const offeneReihe = reihen.find((r) => reihenschluessel(r) === offen?.r)
  const offeneSpalte = spalten.find((s) => spaltenschluessel(s) === offen?.s)
  const offeneZelle = offeneReihe && offeneSpalte ? zelle(zeilen, offeneReihe, offeneSpalte) : undefined
  const fehlerZu = (z: ZeileFormular | undefined) => {
    const i = z ? zeilen.indexOf(z) : -1
    return i < 0 ? [] : Object.entries(fehler).flatMap(([k, v]) => (v && k.startsWith(`zeilen[${i}].`) ? [v] : []))
  }
  const meldungen = reihen.flatMap((r) => spalten.flatMap((s) => { const t = fehlerZu(zelle(zeilen, r, s)); return t.length > 0 ? [{ k: `${reihenschluessel(r)}#${spaltenschluessel(s)}`, text: `${reihentext(r)}, ${spaltentext(s)}: ${t.join(' ')}` }] : [] }))
  const werkstoffwahl = werkstoffe.filter((w) => !w.gesperrt).map((w) => ({ wert: w.nummer, text: w.nummer, suche: `${w.bezeichnung} ${w.kurzname ?? ''}` }))
  const sortenZu = (r: Matrixreihe) => (werkstoffe.find((w) => w.nummer === r.werkstoff)?.sorten ?? []).filter((x) => !x.gesperrt || x.bezeichnung === r.sorte).map((x) => ({ wert: x.bezeichnung, text: x.bezeichnung }))
  const ort = offeneReihe && offeneSpalte ? `${reihentext(offeneReihe)}, ${spaltentext(offeneSpalte)}` : ''
  const setzeOffene = (teil: Partial<ZeileFormular>) => { const key = offeneZelle?.key; onAendern((alt) => alt.map((z) => (z.key === key ? { ...z, ...teil } : z))) }

  return (
    <div ref={region} onKeyDown={onTaste} onPaste={onEinfuegen}>
      {reihen.length === 0 && !neu ? <p className="tw-muted">Zeilen sind Materialien, Spalten Dickenbereiche. Mit einem Material beginnen.</p> : null}
      {reihen.length > 0 ? (
        <div className="tw-tabelle-region">
          <table className="tw-table tw-vk-matrix" aria-label={`Preise nach Material und Dicke${waehrung ? ` in ${waehrung}` : ''}`}>
            <thead>
              <tr>
                <th scope="col">Material</th><th scope="col">Sorte</th><th scope="col">je</th>
                {spalten.map((s, j) => <th key={spaltenschluessel(s)} scope="col"><Dickenkopf s={s} nr={j + 1} onFertig={(x) => setzeSpalte(s, x)} /></th>)}
              </tr>
            </thead>
            <tbody>
              {reihen.map((r, i) => {
                const rk = reihenschluessel(r)
                return (
                  <tr key={rk} data-zeile={rk}>
                    <th scope="row">{r.werkstoff}{zusatz(r) ? <span className="tw-caption">{zusatz(r)}</span> : null}</th>
                    <td><Auswahlliste zelle leer="ohne" eintraege={sortenZu(r)} value={r.sorte} aria-label={`Sorte, ${reihentext(r)}`} onChange={(e) => setzeReihe(r, { sorte: e.target.value, farbe: '' })} /></td>
                    <td><Auswahlliste zelle eintraege={BASISWAHL} value={r.basis} aria-label={`Preis je, ${reihentext(r)}`} onChange={(e) => setzeReihe(r, { basis: e.target.value as Preisbasis })} /></td>
                    {spalten.map((s, j) => {
                      const z = zelle(zeilen, r, s)
                      const mehr = z ? [z.staffel.length > 1 ? `${z.staffel.length} Stufen` : null, z.mindestpreis.trim() ? `mind. ${z.mindestpreis}` : null].filter(Boolean).join(', ') : ''
                      return (
                        <td key={spaltenschluessel(s)}>
                          <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-zelle={`${i},${j}`} data-spalte={spaltenschluessel(s)} aria-label={`${reihentext(r)}, ${spaltentext(s)}`} aria-invalid={fehlerZu(z).length > 0 || undefined}
                            value={z?.staffel[0]?.preis ?? ''} onFocus={(e) => e.target.select()} onChange={(e) => schreibe(r, s, e.target.value)} />
                          {mehr ? <button type="button" className="tw-link tw-caption" tabIndex={-1} aria-label={`${mehr}, ${reihentext(r)}, ${spaltentext(s)}`} onClick={() => oeffne(r, s)}>{mehr}</button> : null}
                        </td>
                      )
                    })}
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      ) : null}
      <div aria-live="polite">{hinweis ? <p className="tw-msg tw-msg-error">{hinweis}</p> : null}</div>
      {meldungen.map((m) => <p key={m.k} className="tw-msg tw-msg-error" role="alert">{m.text}</p>)}
      {offeneZelle ? (
        <section className="tw-vk-zellendetail" aria-label={`Staffel und Mindestpreis, ${ort}`} data-zeile="detail">
          <p className="tw-label">{ort}</p>
          <div className="tw-vk-mehr-inhalt">
            <Staffeleingabe z={offeneZelle} ort={ort} fehler={false} onAendern={setzeOffene} onNeu={(s) => setFokus({ zeile: 'detail', spalte: `ab${s.key}` })} />
            <div className="tw-vk-zusatz">
              <label className="tw-label">Mindestpreis je Position{waehrung ? ` ${waehrung}` : ''}<input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" maxLength={20} aria-label={`Mindestpreis je Position, ${ort}`} value={offeneZelle.mindestpreis} onChange={(e) => setzeOffene({ mindestpreis: e.target.value })} /></label>
              <button type="button" className="tw-btn tw-vk-zu" onClick={() => { if (offen) setFokus({ zeile: offen.r, spalte: offen.s }); setOffen(null) }}>Schließen</button>
            </div>
          </div>
        </section>
      ) : null}
      {neu ? (
        <div className="tw-vk-neu" role="group" aria-label="Neues Material" data-zeile="neu">
          <div className="tw-vk-neufeld"><Auswahlliste zelle filter eintraege={werkstoffwahl} value={neu.werkstoff} data-spalte="werkstoff" aria-label="Werkstoff des neuen Materials" placeholder="Werkstoff" onChange={(e) => {
            const sorten = werkstoffe.find((w) => w.nummer === e.target.value)?.sorten.filter((x) => !x.gesperrt) ?? []
            setNeu({ ...neu, werkstoff: e.target.value, sorte: sorten.length === 1 ? (sorten[0]?.bezeichnung ?? '') : '' })
          }} /></div>
          <div className="tw-vk-neufeld"><Auswahlliste zelle leer="ohne Sorte" eintraege={sortenZu(neu)} value={neu.sorte} aria-label="Sorte des neuen Materials" onChange={(e) => setNeu({ ...neu, sorte: e.target.value })} /></div>
          <button type="button" className="tw-btn" disabled={!neu.werkstoff} onClick={() => fuegeReiheAn(neu)}>Übernehmen</button>
          <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setNeu(null)}>Abbrechen</button>
        </div>
      ) : null}
      <div className="tw-vk-neu">
        {neu ? null : <button type="button" className="tw-btn" onClick={() => { setNeu({ werkstoff: '', sorte: '', form: 'Platte', farbe: '', oberflaeche: '', basis: reihen.at(-1)?.basis ?? basis, preismenge: '1' }); setFokus({ zeile: 'neu', spalte: 'werkstoff' }) }}>Material hinzufügen</button>}
        <span className="tw-vk-dicke" role="group" aria-label="Neue Dicke">
          <input className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" aria-label="Neue Dicke von mm" placeholder="von" value={neueDicke.von} onChange={(e) => setNeueDicke({ ...neueDicke, von: e.target.value })} />–
          <input className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" aria-label="Neue Dicke bis mm" placeholder="bis" value={neueDicke.bis} onChange={(e) => setNeueDicke({ ...neueDicke, bis: e.target.value })} onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); neueSpalte() } }} /> mm
          <button type="button" className="tw-btn" onClick={neueSpalte}>Dicke hinzufügen</button>
        </span>
        <span className="tw-caption">F2: Staffel und Mindestpreis · Einfügen: Block aus einem Tabellenprogramm</span>
      </div>
    </div>
  )
}

/** Dickenbereich im Spaltenkopf; übernommen wird beim Verlassen, damit sich beim Tippen nichts verschiebt. */
function Dickenkopf({ s, nr, onFertig }: { s: Matrixspalte; nr: number; onFertig: (s: Matrixspalte) => boolean }) {
  const [e, setE] = useState(s)
  const fertig = () => { if (!onFertig(e)) setE(s) }
  const feld = (name: 'von' | 'bis') => (
    <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`Dicke ${name} mm, Spalte ${nr}`} value={e[name]} onChange={(x) => setE({ ...e, [name]: x.target.value })}
      onKeyDown={(x) => { if (x.key === 'Enter') { x.preventDefault(); fertig() } }} />
  )
  return <span className="tw-vk-dicke" onBlur={(x) => { if (!x.currentTarget.contains(x.relatedTarget)) fertig() }}>{feld('von')}–{feld('bis')} mm</span>
}
