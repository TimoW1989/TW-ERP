import { useState } from 'react'
import { Card } from '../components/Card'
import { Seitenwahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { useScan } from '../components/werkzeuge/useScan'
import { ApiError, fehlertext } from '../lib/api'
import { formatDate, isoDate } from '../lib/datum'
import { formatNumber, parseNumber } from '../lib/format'
import { useListe, type Listenseite } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'
import { useUngesichert } from '../lib/ungesichert'
import { bestelltabelle, merkeBestellt, shopliste, stueck, vorschlaegeUrl, type Vorschlagszeile } from '../lib/werkzeuge'

const euro = (n: number) => `${formatNumber(n)}\u00A0€`
const OHNE = 'Ohne Lieferant'

/** In die Zwischenablage; ohne verschlüsselte Seite gibt es die neue Schnittstelle nicht, dann über ein verstecktes Feld. */
async function kopiere(text: string): Promise<boolean> {
  try { if (navigator.clipboard) { await navigator.clipboard.writeText(text); return true } } catch { /* weiter mit dem alten Weg */ }
  const feld = document.createElement('textarea')
  feld.value = text
  feld.style.position = 'fixed'
  feld.style.opacity = '0'
  document.body.append(feld)
  feld.select()
  const geht = typeof document.execCommand === 'function' && document.execCommand('copy')
  feld.remove()
  return geht
}
function lade(text: string, name: string) {
  const url = URL.createObjectURL(new Blob(['\uFEFF', text], { type: 'text/csv;charset=utf-8' }))
  const a = document.createElement('a')
  a.href = url
  a.download = name
  a.click()
  window.setTimeout(() => URL.revokeObjectURL(url), 1000)
}

/** Bestellvorschläge für Werkzeuge (WZ51), je Lieferant. TW-ERP bestellt nichts: Die Liste geht in den Shop des Händlers, danach „Als bestellt merken“. */
export function WerkzeugbestellungPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const [bestellt, setBestellt] = useState(false)
  const [seite, setSeite] = useState(1)
  const [stand, setStand] = useState(0)
  const [mengen, setMengen] = useState<Readonly<Record<string, string>>>({})
  const [aus, setAus] = useState<ReadonlySet<string>>(new Set())
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string; neuLaden?: boolean } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const { liste, aktuell, fehler } = useListe<Listenseite<Vorschlagszeile>>(vorschlaegeUrl({ bestellt, seite, groesse: 100 }), setSeite, { stand, ansicht: bestellt ? 'bestellt' : 'offen' })
  useUngesichert(!bestellt && Object.keys(mengen).length > 0)
  useScan((nummer) => onOpen({ page: 'werkzeugkomponente', nummer }))
  const zeilen = liste?.zeilen ?? []
  const gruppen = [...zeilen.reduce((m, z) => { const name = z.lieferant ?? ''; m.set(name, [...(m.get(name) ?? []), z]); return m }, new Map<string, Vorschlagszeile[]>())]
  const text = (z: Vorschlagszeile) => mengen[z.nummer] ?? String(z.vorschlag)
  const menge = (z: Vorschlagszeile) => { const n = parseNumber(text(z)); return Number.isInteger(n) && n >= 1 ? n : null }
  const gewaehlt = (g: readonly Vorschlagszeile[]) => g.filter((z) => !aus.has(z.nummer))
  const neuLaden = () => { setMeldung(null); setMengen({}); setStand((n) => n + 1) }

  /** Gewählte Zeilen mit Mengen; null, wenn eine Menge nicht stimmt. */
  const auswahl = (g: readonly Vorschlagszeile[]): { zeilen: Vorschlagszeile[]; mengen: number[] } | null => {
    const z = gewaehlt(g)
    const falsch = z.find((x) => menge(x) === null)
    if (falsch) { setMeldung({ tone: 'negative', title: `${falsch.nummer}: Bitte eine ganze Zahl ab 1.` }); document.getElementById(`wb-${falsch.nummer}`)?.focus(); return null }
    return { zeilen: z, mengen: z.map((x) => menge(x) ?? 0) }
  }
  const merke = async (positionen: { nummer: string; menge: number; bisher: number }[], titel: string) => {
    if (laeuft || positionen.length === 0) return
    setLaeuft(true)
    try {
      await merkeBestellt(positionen)
      setMengen((alt) => Object.fromEntries(Object.entries(alt).filter(([n]) => !positionen.some((p) => p.nummer === n))))
      setMeldung({ tone: 'positive', title: titel })
      setStand((n) => n + 1)
    } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht gemerkt.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 }) }
    setLaeuft(false)
  }
  const kopiereListe = async (g: readonly Vorschlagszeile[]) => {
    const a = auswahl(g)
    if (!a) return
    const ohne = a.zeilen.filter((z) => !z.bestellnummer).length
    if (await kopiere(shopliste(a.zeilen, a.mengen))) setMeldung({ tone: ohne > 0 ? 'warning' : 'positive', title: `${a.zeilen.length === 1 ? 'Eine Zeile' : `${a.zeilen.length} Zeilen`} kopiert: Bestellnummer und Menge.`, text: ohne > 0 ? 'Wo die Bestellnummer fehlt, steht die Bezeichnung.' : 'Jetzt im Shop des Händlers einfügen.' })
    else setMeldung({ tone: 'negative', title: 'Nicht kopiert.', text: 'Der Browser lässt es hier nicht zu. Bitte die Tabelle herunterladen.' })
  }

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Werkzeuge bestellen</h1>
          <p className="tw-objhead-sub">Was den Meldebestand erreicht hat, je Lieferant. Bestellt wird beim Händler, nicht von hier.</p>
        </div>
        <div className="tw-objhead-actions"><a className="tw-btn" href={hrefFor({ page: 'werkzeugbestand' })}>Werkzeugbestand</a></div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Vorschläge nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={neuLaden}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip> : null}
        <div className="tw-fa-schalter" role="group" aria-label="Ansicht">
          {[{ wert: false, text: 'Zu bestellen' }, { wert: true, text: 'Schon bestellt' }].map((a) => <button key={a.text} type="button" className="tw-btn" aria-pressed={bestellt === a.wert} onClick={() => { setBestellt(a.wert); setSeite(1); setMeldung(null) }}>{a.text}</button>)}
        </div>
        {liste && zeilen.length === 0 ? <Card title={bestellt ? 'Schon bestellt' : 'Zu bestellen'} id="wb-leer"><p className="tw-muted">{bestellt ? 'Nichts ist unterwegs.' : 'Nichts nachzubestellen. Vorgeschlagen wird, was seinen Meldebestand erreicht hat.'}</p></Card> : null}
        {gruppen.map(([name, g], i) => {
          const z = gewaehlt(g)
          const wert = bestellt ? 0 : z.reduce((s, x) => s + (x.preisEuro ?? 0) * (menge(x) ?? 0), 0)
          const ohnePreis = z.filter((x) => x.preisEuro === null || x.preisEuro === undefined).length
          return (
            <Card key={name} title={name || OHNE} id={`wb-${i}`}>
              <div className="tw-tabelle-region">
                <table className="tw-table tw-table-form tw-wz-tabelle tw-wz-bestelltabelle" aria-labelledby={`wb-${i}`} aria-busy={!aktuell}>
                  <thead><tr>{bestellt ? null : <th scope="col" className="tw-fa-wahl"><span className="tw-visually-hidden">Auswahl</span></th>}<th scope="col">Werkzeug</th><th scope="col">Neu im Lager</th><th scope="col" className="tw-wz-schmal">{bestellt ? 'Bestellt' : 'Bestellen'}</th>{bestellt ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
                  <tbody>
                    {g.map((x) => (
                      <tr key={x.nummer}>
                        {bestellt ? null : <td className="tw-fa-wahl"><input type="checkbox" aria-label={`${x.nummer} bestellen`} checked={!aus.has(x.nummer)} onChange={(e) => { const an = e.target.checked; setAus((alt) => { const neu = new Set(alt); if (an) neu.delete(x.nummer); else neu.add(x.nummer); return neu }) }} /></td>}
                        <td className="tw-cell-wrap"><a className="tw-link" href={hrefFor({ page: 'werkzeugkomponente', nummer: x.nummer })}><span className="tw-mono">{x.nummer}</span> {x.bezeichnung}</a>{x.kurztext ? <span className="tw-caption tw-vo-unten">{x.kurztext}</span> : null}<span className="tw-caption tw-vo-unten">{[x.hersteller, x.bestellnummer ?? 'Bestellnummer fehlt'].filter(Boolean).join(' ')}</span></td>
                        <td className="tw-cell-wrap">{stueck(x.bestandNeu)}<span className="tw-caption tw-vo-unten">{`Meldebestand ${formatNumber(x.meldebestand, 0)}`}</span>{!bestellt && x.bestellt > 0 ? <span className="tw-caption tw-vo-unten">{`${stueck(x.bestellt)} sind noch unterwegs`}</span> : null}</td>
                        <td className="tw-wz-schmal">{bestellt ? <>{stueck(x.bestellt)}{x.bestelltAm ? <span className="tw-caption tw-vo-unten">{formatDate(x.bestelltAm)}</span> : null}</>
                          : <><input id={`wb-${x.nummer}`} className="tw-input-cell tw-input-end" inputMode="numeric" maxLength={7} autoComplete="off" aria-label={`Menge ${x.nummer}`} aria-invalid={menge(x) === null || undefined} value={text(x)} onChange={(e) => { const w = e.target.value; setMengen((m) => ({ ...m, [x.nummer]: w })) }} />{x.packung > 1 ? <span className="tw-caption tw-vo-unten">{`Packung ${formatNumber(x.packung, 0)}`}</span> : null}</>}</td>
                        {bestellt ? <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} aria-label={`${x.nummer} doch nicht bestellt`} onClick={() => void merke([{ nummer: x.nummer, menge: 0, bisher: x.bestellt }], `${x.nummer} steht wieder zum Bestellen an.`)}>Doch nicht bestellt</button></td> : null}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {bestellt ? <p className="tw-card-note tw-caption">Kommt die Ware, beim Werkzeug „Einlagern“ buchen. Dann verschwindet sie hier von selbst.</p> : (
                <div className="tw-card-note tw-wz-knopfzeile">
                  <button type="button" className="tw-btn" disabled={z.length === 0} onClick={() => void kopiereListe(g)}>Für den Shop kopieren</button>
                  <button type="button" className="tw-btn" disabled={z.length === 0} onClick={() => { const a = auswahl(g); if (a) lade(bestelltabelle(a.zeilen, a.mengen), `werkzeuge-${isoDate(new Date())}-${(name || 'ohne-lieferant').replace(/[^\p{L}\p{N}]+/gu, '-')}.csv`) }}>Als Tabelle herunterladen</button>
                  <button type="button" className="tw-btn tw-btn-emphasized" disabled={z.length === 0 || laeuft} onClick={() => { const a = auswahl(g); if (a) void merke(a.zeilen.map((x, n) => ({ nummer: x.nummer, menge: x.bestellt + (a.mengen[n] ?? 0), bisher: x.bestellt })), `${a.zeilen.length === 1 ? 'Ein Werkzeug' : `${a.zeilen.length} Werkzeuge`} als bestellt gemerkt.`) }}>Als bestellt merken</button>
                  {wert > 0 ? <span className="tw-caption">{`Zusammen etwa ${euro(wert)}${ohnePreis === 0 ? '' : ohnePreis === 1 ? ', ein Preis fehlt' : `, ${ohnePreis} Preise fehlen`}`}</span> : null}
                </div>
              )}
            </Card>
          )
        })}
        <Seitenwahl liste={liste} onSeite={setSeite} />
      </div>
    </div>
  )
}
