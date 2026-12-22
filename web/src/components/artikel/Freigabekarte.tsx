import { useEffect, useState } from 'react'
import type { Artikel } from '../../lib/material'
import { hrefFor } from '../../lib/router'
import { gebeArtikelFrei, getFreigabestand, type Freigabestand } from '../../lib/vorartikel'
import { Card } from '../Card'
import { StatusBadge } from '../StatusBadge'

/**
 * Freigabe eines Vorartikels zum Auftrag: was noch fehlt (gesicherter Stand) und der Knopf der Arbeitsvorbereitung. Ohne Recht
 * zeigt die Karte nur, was fehlt. Jeder offene Punkt führt zu seinem Feld, „Geführt ergänzen“ in die Führung aus MM05.
 */
export function Freigabekarte({ artikel, darfFreigeben, geaendert, onFreigegeben, onFehler }: {
  artikel: Artikel
  darfFreigeben: boolean
  /** Ungesicherte Eingaben: erst sichern, dann freigeben. */
  geaendert: boolean
  onFreigegeben: (a: Artikel) => void
  onFehler: (e: unknown) => void
}) {
  const [stand, setStand] = useState<Freigabestand | null>(null)
  const [arbeitet, setArbeitet] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getFreigabestand(artikel.id, ctrl.signal).then(setStand, () => undefined)
    return () => ctrl.abort()
  }, [artikel.id, artikel.version])

  const freigeben = async () => {
    setArbeitet(true)
    try {
      onFreigegeben(await gebeArtikelFrei(artikel.id, artikel.version))
    } catch (e) {
      onFehler(e)
    } finally {
      setArbeitet(false)
    }
  }
  const fehlend = Object.entries(stand?.fehlend ?? {})
  const zumFeld = (feld: string) => {
    const ziel = document.getElementById(`mm-${feld}`) ?? document.getElementById(feld === 'index' ? 'card-mm-indizes' : `card-mm-${feld}`)
    ziel?.scrollIntoView({ block: 'center' })
    ziel?.focus({ preventScroll: true })
  }
  return (
    <Card title="Freigabe zum Auftrag" id="card-mm-freigabe" actions={stand ? (stand.freigebbar ? <StatusBadge tone="positive">vollständig</StatusBadge> : <StatusBadge tone="warning">{`${fehlend.length} offen`}</StatusBadge>) : undefined}>
      <div className="tw-form">
        {fehlend.length ? <ul className="tw-punkte" aria-label="Zur Freigabe fehlt">{fehlend.map(([feld, t]) => <li key={feld}><button type="button" className="tw-link" onClick={() => zumFeld(feld)}>{t}</button></li>)}</ul> : null}
        {stand?.hinweise.length ? <ul className="tw-punkte tw-caption" aria-label="Hinweise">{stand.hinweise.map((t) => <li key={t}>{t}</li>)}</ul> : null}
        <p className="tw-caption">Vorartikel gehen in Kalkulation und Angebot. Lager, Einkauf und Fertigung nehmen den Artikel erst nach der Freigabe; die Nummer bleibt.</p>
        {darfFreigeben ? (
          <div className="tw-form-row">
            <button type="button" className="tw-btn tw-btn-emphasized" disabled={arbeitet || geaendert || !stand?.freigebbar} onClick={() => void freigeben()}>Artikel freigeben</button>
            {fehlend.length ? <a className="tw-btn" href={hrefFor({ page: 'vorartikel-freigeben', nummer: artikel.nummer })}>Geführt ergänzen</a> : null}
            {geaendert ? <span className="tw-caption">Erst sichern.</span> : null}
          </div>
        ) : <p className="tw-caption">Freigeben darf die Arbeitsvorbereitung.</p>}
      </div>
    </Card>
  )
}
