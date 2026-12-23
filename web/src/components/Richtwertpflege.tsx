import { useEffect, useState } from 'react'
import { ApiError, getRichtwerte, updateRichtwert, type RichtwertAusgabe, type Richtwerttabelle, fehlertext } from '../lib/api'
import { formatNumber, parseNumber, zahlmeldung } from '../lib/format'
import { formularstand, useUngesichert } from '../lib/ungesichert'
import { MessageStrip } from './MessageStrip'
import { StatusBadge } from './StatusBadge'

/** Zahl ohne Nullen am Ende („0,3“, „12“). */
const anzeige = (n: number | undefined, stellen: number) => (n === undefined ? '' : stellen === 0 ? formatNumber(n, 0) : formatNumber(n, stellen).replace(/,?0+$/, ''))

/**
 * Richtwerttabelle einer Technologie in KA11, allein aus ihrer Definition gezeichnet (Schlüssel, Spalten, Einheiten; Grenzen prüft
 * der Server). Wie bei den Schnittwerten: geänderte Zeilen werden „Firma“, Enter sichert die Zeile, Esc verwirft.
 */
export function Richtwertpflege({ technologie, tabelle, aendern, stand }: {
  technologie: string
  tabelle: Richtwerttabelle
  aendern: boolean
  /** Ändert sich, wenn die Seite die Zeilen neu laden soll (Richtwerte ergänzt). */
  stand: number
}) {
  const [liste, setListe] = useState<RichtwertAusgabe[] | null>(null)
  const [meldung, setMeldung] = useState<{ ok: boolean; text: string } | null>(null)
  const [bearbeiten, setBearbeiten] = useState<{ id: string; werte: Record<string, string>; hinweis: string } | null>(null)
  const [geoeffnet, setGeoeffnet] = useState('')
  useUngesichert(bearbeiten !== null && formularstand(bearbeiten) !== geoeffnet)

  useEffect(() => {
    const ctrl = new AbortController()
    getRichtwerte(technologie, tabelle.kennung, ctrl.signal).then(setListe, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ ok: false, text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [technologie, tabelle.kennung, stand])

  const starte = (z: RichtwertAusgabe) => {
    const zeile = { id: z.id, hinweis: z.herkunft === 'Richtwert' ? '' : (z.hinweis ?? ''), werte: Object.fromEntries(tabelle.spalten.map((s) => [s.name, anzeige(z.werte[s.name], s.stellen)])) }
    setGeoeffnet(formularstand(zeile))
    setBearbeiten(zeile)
  }
  const sichere = async (z: RichtwertAusgabe) => {
    if (!bearbeiten) return
    const werte = Object.fromEntries(tabelle.spalten.map((s) => { const t = bearbeiten.werte[s.name] ?? ''; return [s.name, t.trim() ? parseNumber(t) : null] }))
    if (Object.values(werte).some((w) => w !== null && Number.isNaN(w))) {
      setMeldung({ ok: false, text: zahlmeldung(Object.values(bearbeiten.werte).find((t) => t.trim() && Number.isNaN(parseNumber(t))), 'Nur Zahlen eintragen, z. B. 0,25.') })
      return
    }
    try {
      const neu = await updateRichtwert(z.id, { werte, hinweis: bearbeiten.hinweis.trim() || null, version: z.version })
      setListe((l) => (l ?? []).map((x) => (x.id === neu.id ? neu : x)))
      setBearbeiten(null)
      setMeldung({ ok: true, text: `${z.schluessel.join(' / ')}: eigener Wert gesichert (Herkunft Firma).` })
    } catch (e) {
      setMeldung({ ok: false, text: e instanceof ApiError && e.status === 409 ? 'Die Zeile wurde inzwischen geändert. Liste neu laden.' : fehlertext(e) })
    }
  }

  return (
    <>
      {tabelle.hinweis ? <p className="tw-caption">{tabelle.hinweis}</p> : null}
      {meldung ? <MessageStrip tone={meldung.ok ? 'positive' : 'negative'} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
      <section className="tw-card" aria-labelledby="rw-titel">
        <h2 id="rw-titel" className="tw-visually-hidden">{tabelle.bezeichnung}</h2>
        <table className="tw-table tw-table-form" aria-labelledby="rw-titel">
          <thead>
            <tr>
              {tabelle.schluessel.map((s) => <th key={s} scope="col">{s}</th>)}
              {tabelle.spalten.map((s) => <th key={s.name} scope="col" className="tw-end">{s.einheit ? `${s.bezeichnung} ${s.einheit}` : s.bezeichnung}</th>)}
              <th scope="col">Herkunft</th>
              <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
            </tr>
          </thead>
          <tbody>
            {(liste ?? []).map((z) => {
              const b = bearbeiten?.id === z.id ? bearbeiten : null
              const bez = z.schluessel.join(' / ')
              return (
                <tr key={z.id} onKeyDown={(e) => {
                  if (!b) return
                  if (e.key === 'Enter') { e.preventDefault(); void sichere(z) }
                  if (e.key === 'Escape') { e.preventDefault(); setBearbeiten(null) }
                }}>
                  {tabelle.schluessel.map((s, i) => <td key={s}>{z.schluessel[i] ?? ''}</td>)}
                  {tabelle.spalten.map((s) => (
                    <td key={s.name} className="tw-end">
                      {b ? (
                        <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`${s.bezeichnung} ${bez}`} value={b.werte[s.name] ?? ''}
                          onChange={(e) => setBearbeiten({ ...b, werte: { ...b.werte, [s.name]: e.target.value } })} />
                      ) : anzeige(z.werte[s.name], s.stellen)}
                    </td>
                  ))}
                  <td>
                    {b ? (
                      <input className="tw-input-cell" aria-label={`Hinweis ${bez}`} placeholder="Hinweis, z. B. Quelle" maxLength={200} value={b.hinweis} onChange={(e) => setBearbeiten({ ...b, hinweis: e.target.value })} />
                    ) : <span title={z.hinweis ?? undefined}><StatusBadge tone={z.herkunft === 'Richtwert' ? 'warning' : 'positive'}>{z.herkunft}</StatusBadge></span>}
                  </td>
                  <td>
                    {b ? (
                      <>
                        <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => void sichere(z)}>Sichern</button>{' '}
                        <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setBearbeiten(null)}>Abbrechen</button>
                      </>
                    ) : aendern ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${bez} ändern`} onClick={() => starte(z)}>Ändern</button> : null}
                  </td>
                </tr>
              )
            })}
            {liste?.length === 0 ? <tr><td colSpan={tabelle.schluessel.length + tabelle.spalten.length + 2} className="tw-muted">Noch keine Zeilen; „Fehlende Richtwerte ergänzen“ übernimmt die mitgelieferten.</td></tr> : null}
          </tbody>
        </table>
      </section>
    </>
  )
}
