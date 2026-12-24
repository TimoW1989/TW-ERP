import { useEffect, useState } from 'react'
import { fehlertext } from '../lib/api'
import { demozusatzAnlegen, getDemozusaetze, type Demozusatz as Paket, type Demozusatzergebnis } from '../lib/benutzer'
import { Card } from './Card'
import { MessageStrip } from './MessageStrip'

const ergebnistext = (r: Demozusatzergebnis) =>
  r.angelegt === 0 && r.hinweise.length === 0 ? `Alle ${r.vorhanden} waren schon vorhanden.` : `${r.angelegt} angelegt, ${r.vorhanden} schon vorhanden.`

/** Zusätzliche Testdaten im Demomandanten (SCC4). Der Server bietet sie nur dort und nie in der Produktivumgebung an; ohne Angebot fehlt die Karte. */
export function Demozusatz() {
  const [pakete, setPakete] = useState<Paket[]>([])
  /** Kennung des Pakets, das gerade angelegt wird. */
  const [laeuft, setLaeuft] = useState<string | null>(null)
  const [meldung, setMeldung] = useState<{ tone: 'positive' | 'warning' | 'negative'; titel: string; text: string } | null>(null)

  useEffect(() => {
    const ctrl = new AbortController()
    getDemozusaetze(ctrl.signal).then(setPakete, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', titel: 'Testdaten nicht geladen.', text: fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [])

  const anlegen = async (p: Paket) => {
    setLaeuft(p.kennung)
    setMeldung(null)
    try {
      const r = await demozusatzAnlegen(p.kennung)
      setMeldung({ tone: r.hinweise.length ? 'warning' : 'positive', titel: `${p.bezeichnung}: ${ergebnistext(r)}`, text: r.hinweise.length ? `Nicht angelegt: ${r.hinweise.join(' ')}` : '' })
    } catch (e) {
      setMeldung({ tone: 'negative', titel: `${p.bezeichnung} nicht angelegt.`, text: fehlertext(e) })
    } finally {
      setLaeuft(null)
    }
  }

  if (pakete.length === 0 && !meldung) return null
  return (
    <Card title="Testdaten ergänzen" id="card-demozusatz">
      {meldung ? <MessageStrip tone={meldung.tone} title={meldung.titel} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
      <table className="tw-table tw-demozusatz" aria-labelledby="card-demozusatz">
        <thead>
          <tr><th scope="col">Paket</th><th scope="col">Inhalt</th><th scope="col"><span className="tw-visually-hidden">Aktionen</span></th></tr>
        </thead>
        <tbody>
          {pakete.map((p) => (
            <tr key={p.kennung}>
              <td>{p.bezeichnung}</td>
              <td className="tw-cell-wrap">{p.beschreibung}</td>
              <td className="tw-end"><button type="button" className="tw-btn" disabled={laeuft !== null} onClick={() => void anlegen(p)}>{laeuft === p.kennung ? 'Wird angelegt …' : `${p.bezeichnung} anlegen`}</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="tw-card-note tw-caption">Nur im Demo-Mandanten. Vorhandene Daten bleiben unverändert, ein zweiter Klick legt nichts doppelt an. Nach dem Zurücksetzen der Demodaten hier neu anlegen.</p>
    </Card>
  )
}
