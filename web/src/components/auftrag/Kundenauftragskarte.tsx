import { useEffect, useState } from 'react'
import { fehlertext } from '../../lib/api'
import { getKundenauftraege, offeneMenge, seit, type Kundenauftraege } from '../../lib/auftragTermine'
import { useDarf } from '../../lib/berechtigungen'
import { formatDate } from '../../lib/datum'
import { listenUrl } from '../../lib/listenseite'
import { geldText } from '../../lib/preise'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'
import { StatusBadge } from '../StatusBadge'
import { Rahmenliste } from './Rahmenkarten'

/** Aufträge am Kunden: was als Nächstes hinausgeht, was noch zu bestätigen ist und der Umsatz. Nur mit dem Recht auf Aufträge einsetzen; der Server prüft es noch einmal und lässt Preise weg, wo das Recht fehlt. */
export function Kundenauftragskarte({ nummer }: { nummer: string }) {
  const darf = useDarf()
  const [k, setK] = useState<Kundenauftraege | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getKundenauftraege(nummer, ctrl.signal).then(setK, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [nummer])
  const neu = darf('auftrag.auftrag.anlegen') ? <a className="tw-btn" href={hrefFor({ page: 'auftrag-anlegen', partner: nummer })}>Auftrag anlegen</a> : undefined
  return (
    <Card title="Aufträge" id="card-kundenauftraege" actions={neu}>
      <div className="tw-card-note tw-vk-kunde">
        {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
        {k?.auftraege === 0 ? <p className="tw-muted">Noch kein Auftrag.</p> : null}
        {k && k.auftraege > 0 && k.offen === 0 ? <p className="tw-muted">Keine Lieferung steht aus.</p> : null}
        {k && k.lieferungen.length > 0 ? (
          <ul aria-label="Nächste Lieferungen">
            {k.lieferungen.map((z) => (
              <li key={`${z.auftrag}/${z.position}/${z.einteilung}`}>
                <span data-tag>{formatDate(z.termin)}</span> {z.verzug > 0 ? <StatusBadge tone="negative">{seit(z.verzug)}</StatusBadge> : null}{z.halt ? <StatusBadge tone="negative">Halt</StatusBadge> : null}
                <span className="tw-vo-unten">{offeneMenge(z)} {z.bezeichnung}</span>
                <span className="tw-caption"><a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: z.auftrag })}>{`Auftrag ${z.auftrag}`}</a>{z.bestellnummer ? `, Bestellung ${z.bestellnummer}` : ''}</span>
              </li>
            ))}
          </ul>
        ) : null}
        {k && k.offen > 0 ? <p><a className="tw-link" href={listenUrl(hrefFor({ page: 'termine' }), { kunde: nummer, zeitraum: 'Alle' })}>{k.offen === 1 ? 'Offene Lieferung in VA06' : `Alle ${k.offen} offenen Lieferungen`}</a>{k.ueberfaellig > 0 ? `, ${k.ueberfaellig} überfällig` : ''}</p> : null}
        {k && k.rahmen.length > 0 ? <><h3 className="tw-label">Laufende Rahmen</h3><Rahmenliste zeilen={k.rahmen} abrufen={darf('auftrag.auftrag.anlegen')} /></> : null}
        {k && k.unbestaetigt.length > 0 ? (
          <ul aria-label="Noch nicht bestätigt">
            {k.unbestaetigt.map((u) => (
              <li key={u.nummer}><a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: u.nummer })}>{`Auftrag ${u.nummer}`}</a> <StatusBadge tone="warning">nicht bestätigt</StatusBadge>
                <span className="tw-caption">{`${u.bestellnummer ? `Bestellung ${u.bestellnummer}, ` : ''}eingegangen ${formatDate(u.eingang)}${u.wunschtermin ? `, Wunsch ${formatDate(u.wunschtermin)}` : ''}`}</span></li>
            ))}
            {k.unbestaetigtGesamt > k.unbestaetigt.length ? <li className="tw-caption">{`und ${k.unbestaetigtGesamt - k.unbestaetigt.length} weitere`}</li> : null}
          </ul>
        ) : null}
        {(k?.umsatz ?? []).map((u) => (
          <dl key={u.waehrung} className="tw-vo-umsatz" aria-label={`Umsatz in ${u.waehrung}`}>
            <dt>Noch zu liefern</dt><dd>{geldText(u.offen, u.waehrung)}</dd>
            <dt>{`Geliefert ${u.jahr}`}</dt><dd>{geldText(u.geliefert, u.waehrung)}</dd>
            <dt>{`Geliefert ${u.jahr - 1}`}</dt><dd>{geldText(u.geliefertVorjahr, u.waehrung)}</dd>
          </dl>
        ))}
        {k && k.auftraege > 0 ? <p><a className="tw-link" href={listenUrl(hrefFor({ page: 'auftraege' }), { kunde: nummer })}>Laufende Aufträge</a></p> : null}
      </div>
    </Card>
  )
}
