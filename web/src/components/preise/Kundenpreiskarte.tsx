import { useEffect, useState } from 'react'
import { fehlertext } from '../../lib/api'
import { formatDate } from '../../lib/datum'
import { getKundenpreise, type Kundenpreise } from '../../lib/preispflege'
import { STAND } from '../../lib/preise'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'
import { StatusBadge } from '../StatusBadge'
import { Staffeltabelle } from './Staffeltabelle'

const bis = (tag: string | null) => (tag ? ` bis ${formatDate(tag)}` : '')

/** Preise am Kunden: seine Preisblätter und Vereinbarungen. Nur mit dem Recht auf Preislisten einsetzen; der Server prüft es noch einmal. */
export function Kundenpreiskarte({ nummer }: { nummer: string }) {
  const [p, setP] = useState<Kundenpreise | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getKundenpreise(nummer, ctrl.signal).then(setP, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [nummer])
  return (
    <Card title="Preise" id="card-kundenpreise">
      <div className="tw-card-note tw-vk-kunde">
        {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
        {p && p.listen.length === 0 && p.anzahlVereinbarungen === 0 ? <p className="tw-muted">Keine eigenen Preise, es gelten die Standardpreise.</p> : null}
        {p && p.listen.length > 0 ? (
          <ul aria-label="Preisblätter">
            {p.listen.map((l) => (
              <li key={`${l.nummer}/${l.version}`}>
                <a className="tw-link" href={hrefFor({ page: 'preisliste', nummer: l.nummer, version: l.version })}>{l.nummer}/{l.version} {l.bezeichnung}</a>{' '}
                <StatusBadge tone={STAND[l.stand].tone}>{STAND[l.stand].text}</StatusBadge>
                <span className="tw-caption">ab {formatDate(l.gueltigAb)}{bis(l.gueltigBis)}</span>
              </li>
            ))}
          </ul>
        ) : null}
        {p && p.vereinbarungen.length > 0 ? (
          <ul aria-label="Vereinbarte Preise">
            {p.vereinbarungen.map((v) => (
              <li key={v.nummer}>
                <a className="tw-link" href={hrefFor({ page: 'vereinbarung', nummer: v.nummer })}>{v.artikel}{v.index ? `/${v.index}` : ''} {v.artikelBezeichnung ?? ''}</a>
                <Staffeltabelle staffel={v.stufen} basis={v.einheit} preismenge={v.preismenge} waehrung={v.waehrung} />
                <span className="tw-caption">{v.beleg}, ab {formatDate(v.gueltigAb)}{bis(v.gueltigBis)}{v.abgeloestDurch ? `, abgelöst durch ${v.abgeloestDurch}` : ''}</span>
              </li>
            ))}
          </ul>
        ) : null}
        {p && p.anzahlVereinbarungen > p.vereinbarungen.length ? <a className="tw-link" href={`${hrefFor({ page: 'vereinbarungen' })}?kunde=${encodeURIComponent(nummer)}`}>Alle {p.anzahlVereinbarungen} vereinbarten Preise</a> : null}
      </div>
    </Card>
  )
}
