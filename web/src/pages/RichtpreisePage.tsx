import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { formatNumber, parseNumber, preiswert, zahlmeldung } from '../lib/format'
import { getRichtpreisAenderungen, getRichtpreise, setzeRichtpreis, type Richtpreiszeile } from '../lib/kalkulationsteil'
import { hrefFor } from '../lib/router'
import { feldInZeile, fokussiere, zeilenrichtung } from '../lib/tabellentasten'
import { useUngesichert } from '../lib/ungesichert'

/** Heutiges Datum als ISO-Tag in Ortszeit. */
const heute = () => new Date().toLocaleDateString('sv-SE')

/**
 * Richtpreise je Werkstoff in €/kg (KA13): Altwerte. Bis zur Übernahme in die Materialpreise (VK16) rechnet die Kalkulation mit ihnen und sie lassen sich
 * pflegen, danach nur noch lesen. Geänderte Preise bekommen den heutigen Stand, wenn keiner eingetragen wird.
 */
export function RichtpreisePage() {
  const darf = useDarf()
  const [zeilen, setZeilen] = useState<Richtpreiszeile[] | null>(null)
  const abgeloest = zeilen?.some((z) => z.gesperrt) ?? false
  const aendern = darf('kalkulation.richtpreis.aendern') && !abgeloest
  const [eingaben, setEingaben] = useState<Readonly<Record<string, { preis: string; stand: string }>>>({})
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [sichert, setSichert] = useState(false)
  const [verlauf, setVerlauf] = useState<string | null>(null)
  const geaendert = Object.keys(eingaben)
  useUngesichert(geaendert.length > 0)

  const lade = useCallback((signal?: AbortSignal) => getRichtpreise(signal).then(setZeilen, (e: unknown) => { if (!signal?.aborted) setMeldung({ tone: 'negative', title: 'Richtpreise nicht geladen.', text: fehlertext(e) }) }), [])
  useEffect(() => {
    const ctrl = new AbortController()
    void lade(ctrl.signal)
    return () => ctrl.abort()
  }, [lade])
  const ladeVerlauf = useCallback((signal: AbortSignal) => getRichtpreisAenderungen(verlauf ?? '', signal), [verlauf])

  const wert = (z: Richtpreiszeile) => eingaben[z.werkstoff] ?? { preis: preiswert(z.richtpreisEuro), stand: z.stand ?? '' }
  const setze = (z: Richtpreiszeile, teil: Partial<{ preis: string; stand: string }>) => setEingaben((e) => {
    const neu = { ...wert(z), ...teil }
    const { [z.werkstoff]: _, ...rest } = e
    return neu.preis === preiswert(z.richtpreisEuro) && neu.stand === (z.stand ?? '') ? rest : { ...rest, [z.werkstoff]: neu }
  })

  const sichern = async () => {
    if (!zeilen || sichert || geaendert.length === 0) return
    setSichert(true)
    const offen: Record<string, string> = {}
    let gesichert = 0
    for (const z of zeilen.filter((x) => eingaben[x.werkstoff])) {
      const { preis, stand } = wert(z)
      const n = preis.trim() ? parseNumber(preis) : null
      if (n !== null && Number.isNaN(n)) { offen[z.werkstoff] = zahlmeldung(preis, 'Keine Zahl.'); continue }
      try {
        // Neuer Preis ohne neuen Stand: der Server setzt heute.
        const neu = await setzeRichtpreis(z.werkstoff, n, stand && stand !== z.stand ? stand : n === z.richtpreisEuro ? z.stand : null, z.version)
        gesichert++
        setZeilen((l) => (l ?? []).map((x) => (x.werkstoff === neu.werkstoff ? neu : x)))
        setEingaben((e) => { const { [z.werkstoff]: _, ...rest } = e; return rest })
      } catch (e) {
        offen[z.werkstoff] = e instanceof ApiError ? (e.fields.preisEuro ?? e.fields.stand ?? e.message) : fehlertext(e)
      }
    }
    setFehler(offen)
    setSichert(false)
    const nicht = Object.keys(offen)
    setMeldung(nicht.length > 0
      ? { tone: 'negative', title: `${nicht.length === 1 ? 'Ein Richtpreis' : `${nicht.length} Richtpreise`} nicht gesichert.`, text: nicht.map((w) => `${w}: ${offen[w] ?? ''}`).join(' ') }
      : { tone: 'positive', title: `${gesichert === 1 ? 'Richtpreis' : `${gesichert} Richtpreise`} gesichert.`, text: 'Neue Materialpositionen schlagen ihn vor; gesicherte Kalkulationen behalten ihren Preis.' })
  }

  const gepflegt = zeilen?.filter((z) => z.richtpreisEuro != null).length ?? 0
  return (
    <div className="tw-listpage" onKeyDown={(e) => { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() } }}>
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Richtpreise Material</h1>
          <p className="tw-objhead-sub">{zeilen ? `€/kg je Werkstoff für die Vorkalkulation; ${gepflegt} von ${zeilen.length} gepflegt` : 'wird geladen …'}</p>
        </div>
        <div className="tw-objhead-actions">
          {aendern ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || geaendert.length === 0} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {zeilen && darf('preise.einsatz.sehen') ? (
          <MessageStrip tone="information" title={abgeloest ? 'Abgelöst durch die Materialpreise.' : 'Übernahme steht aus.'} actions={<a className="tw-btn" href={hrefFor({ page: 'materialpreise' })}>Materialpreise öffnen</a>}>
            {abgeloest ? 'Die Kalkulation rechnet nicht mehr mit diesen Werten; sie bleiben zum Nachlesen stehen.' : 'Noch rechnet die Kalkulation mit diesen Werten. Nach der Übernahme pflegt man sie unter „Materialpreise“.'}
          </MessageStrip>
        ) : null}
        <section className="tw-card" aria-labelledby="rp-titel">
          <h2 id="rp-titel" className="tw-visually-hidden">Richtpreise</h2>
          <table className="tw-table tw-table-form" aria-labelledby="rp-titel" onKeyDown={(e) => {
            const feld = e.target as HTMLElement
            const richtung = zeilenrichtung(e)
            const i = (zeilen ?? []).findIndex((z) => z.werkstoff === feld.closest<HTMLElement>('[data-zeile]')?.dataset.zeile)
            const naechste = richtung === null || i < 0 ? undefined : zeilen?.[i + richtung]
            if (!naechste) return
            e.preventDefault()
            fokussiere(feldInZeile(e.currentTarget, naechste.werkstoff, feld.dataset.spalte ?? 'preis'))
          }}>
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Werkstoff</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col" className="tw-end">Dichte g/cm³</th>
                <th scope="col" className="tw-end">Richtpreis €/kg</th>
                <th scope="col">Stand</th>
                <th scope="col"><span className="tw-visually-hidden">Hinweis</span></th>
              </tr>
            </thead>
            <tbody>
              {(zeilen ?? []).map((z) => (
                <tr key={z.werkstoff} data-zeile={z.werkstoff}>
                  <td className="tw-mono">{z.werkstoff}</td>
                  <td>{z.bezeichnung ?? 'nicht mehr im Stamm'}</td>
                  <td className="tw-end">{z.dichteGcm3 === null ? '–' : formatNumber(z.dichteGcm3)}</td>
                  <td className="tw-end">
                    {aendern ? (
                      <input className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" data-spalte="preis" aria-label={`Richtpreis ${z.werkstoff}`} aria-invalid={fehler[z.werkstoff] ? true : undefined} value={wert(z).preis} onChange={(e) => setze(z, { preis: e.target.value })} />
                    ) : z.richtpreisEuro == null ? '–' : formatNumber(z.richtpreisEuro)}
                  </td>
                  <td>
                    {aendern ? (
                      <input type="date" className="tw-input-cell" data-spalte="stand" aria-label={`Stand ${z.werkstoff}`} max={heute()} value={wert(z).stand} onChange={(e) => setze(z, { stand: e.target.value })} />
                    ) : z.stand ? formatDate(z.stand) : '–'}
                  </td>
                  <td>
                    {fehler[z.werkstoff] ? <span className="tw-caption tw-msg-error">{fehler[z.werkstoff]}</span> : z.alt ? <span className="tw-caption">älter als 90 Tage, prüfen</span> : null}{' '}
                    {z.version > 0 ? <button type="button" className="tw-link" aria-label={`Verlauf ${z.werkstoff}`} aria-pressed={verlauf === z.werkstoff} onClick={() => setVerlauf((v) => (v === z.werkstoff ? null : z.werkstoff))}>Verlauf</button> : null}
                  </td>
                </tr>
              ))}
              {zeilen?.length === 0 ? <tr><td colSpan={6} className="tw-muted">Keine Werkstoffe im Stamm (MW01).</td></tr> : null}
            </tbody>
          </table>
        </section>
        {verlauf ? <Aenderungen laden={ladeVerlauf} stand={`${verlauf}-${zeilen?.find((z) => z.werkstoff === verlauf)?.version ?? 0}`} /> : null}
      </div>
    </div>
  )
}
