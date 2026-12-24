import { StatusBadge } from '../StatusBadge'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'
import { folgtTeil, type Angebot } from '../../lib/angebot'
import { formatDate, formatTag } from '../../lib/datum'
import { inhaltUrl } from '../../lib/dokumente'
import { formatNumber } from '../../lib/format'
import { geldText, jeText } from '../../lib/preise'
import { hrefFor } from '../../lib/router'
import { nachAblauf } from './texte'

/** Warum eine zweite Person freigeben muss, und wie weit das ist. `ungesichert`: Der Stand gilt der Vorschau, entschieden ist nichts. */
export function Freigabehinweis({ a, ungesichert }: { a: Angebot; ungesichert: boolean }) {
  const f = a.freigabe
  if (a.status !== 'Entwurf') return f.status === 'Erteilt' ? <p className="tw-caption">{`Freigegeben von ${f.entschiedenVon ?? '–'}${f.text ? `: ${f.text}` : ''}`}</p> : null
  const gruende = f.gruende.length > 0 ? `${f.gruende.join('; ')}.` : ''
  const bitte = f.bitte ? ` Bitte dazu: ${f.bitte}` : ''
  if (!f.sperrt && f.erstBeimSichern) return <p className="tw-caption">Preis unter dem kalkulierten: Ob eine zweite Person freigeben muss, zeigt sich beim Sichern.</p>
  if (!f.sperrt) return f.status === 'Erteilt' ? <MessageStrip tone="positive" title={`Freigegeben von ${f.entschiedenVon ?? '–'}.`}>{f.text ?? 'Das Angebot lässt sich ausgeben.'}</MessageStrip> : null
  if (f.geaendert.length > 0) return <MessageStrip tone="warning" title="Die Freigabe gilt nicht mehr.">{`${f.geaendert.join('; ')}. ${gruende}`}</MessageStrip>
  if (f.status === 'Angefordert' && !ungesichert) return <MessageStrip tone="information" title={`Wartet auf die Freigabe, angefordert von ${f.angefordertVon ?? '–'}.`}>{`${gruende}${bitte}${f.hindernis ? ` ${f.hindernis}` : ''}`}</MessageStrip>
  if (f.status === 'Abgelehnt') return <MessageStrip tone="warning" title={`Zurückgegeben von ${f.entschiedenVon ?? '–'}.`}>{`${f.text ?? ''} Grund für die Freigabe: ${gruende}`}</MessageStrip>
  return <MessageStrip tone="warning" title="Eine zweite Person muss freigeben.">{gruende}</MessageStrip>
}

/** Offenes Angebot beim Kunden: nächster Termin und die Gespräche. */
export function Nachfasskarte({ a, onNachfassen }: { a: Angebot; onNachfassen?: () => void }) {
  const offen = a.status === 'Freigegeben' || a.status === 'Versendet'
  if (!offen && a.nachfassungen.length === 0) return null
  return (
    <Card title="Nachfassen" id="card-va-nachfassen" actions={onNachfassen ? <button type="button" className="tw-btn" onClick={onNachfassen}>Nachgefasst …</button> : undefined}>
      {a.abgelaufen ? <MessageStrip tone="warning" title={`Seit ${formatDate(a.gueltigBis)} abgelaufen.`}>Zum Verlängern eine neue Version anlegen.</MessageStrip> : null}
      {offen ? <p data-tag>{a.nachfassenAm ? `Nächster Termin: ${formatDate(a.nachfassenAm)}` : a.status === 'Freigegeben' ? 'Noch nicht als versendet gemeldet.' : 'Kein Termin offen; kurz vor dem Ablauf kommt noch eine Aufgabe.'}</p> : null}
      {offen && !a.abgelaufen && a.nachfassenAm && a.nachfassenAm > a.gueltigBis ? <p className="tw-va-hinweis">{`Der Termin liegt ${nachAblauf(a)}.`}</p> : null}
      {a.nachfassungen.length > 0 ? (
        <ul className="tw-list-plain">
          {a.nachfassungen.map((n) => <li key={n.zeit}><span>{n.text}</span> <span className="tw-caption" data-tag>{`${formatTag(n.zeit)}, ${n.von}`}</span></li>)}
        </ul>
      ) : null}
      {offen ? <p className="tw-caption"><a className="tw-link" href={hrefFor({ page: 'angebote-nachfassen' })}>Alle offenen Angebote</a></p> : null}
    </Card>
  )
}

/** Nach einer Teilabsage: Die Summe steht so im Beleg, zu bestellen ist nur noch der Rest. */
export function OffenerWert({ a }: { a: Pick<Angebot, 'offenerWert' | 'waehrung' | 'positionen'> }) {
  if (a.offenerWert === null) return null
  const abgesagt = a.positionen.filter((p) => p.antwort?.antwort === 'Abgesagt').map((p) => p.nummer)
  return (
    <>
      <p className="tw-caption">Angebotssumme, wie ausgegeben</p>
      <p>Noch offen <strong>{geldText(a.offenerWert, a.waehrung)}</strong>{` ohne ${abgesagt.length === 1 ? 'die abgesagte Position' : 'die abgesagten Positionen'} ${abgesagt.join(', ')} und ohne Zuschläge`}</p>
    </>
  )
}

/** Was der Kunde geantwortet hat: Bestellung oder Absage, je Position. */
/** `onZuruecknehmen` nur, solange das Angebot offen ist: hebt eine einzelne Absage auf. */
export function Antwortkarte({ a, onVereinbaren, onZuruecknehmen }: { a: Angebot; onVereinbaren?: () => void; onZuruecknehmen?: (position: number) => void }) {
  const x = a.abschluss
  const positionen = a.positionen.filter((p) => p.antwort)
  if (!x && positionen.length === 0) return null
  const angaben: [string, string | null | undefined][] = x ? [
    ['Bestellung', x.bestellart === 'Telefonisch' ? `am Telefon${x.bestellnummer ? `, ${x.bestellnummer}` : ''}` : x.bestellnummer], ['Vom', x.bestelldatum ? formatDate(x.bestelldatum) : null], ['Bestellt von', x.besteller],
    ['Bestellwert', x.wert === null ? null : `${geldText(x.wert, a.waehrung)}, ohne Zuschläge`], ['Absagegrund', [x.absagegrund, x.absagetext].filter(Boolean).join(': ')], ['Trotz Warnung angenommen', x.entscheidung], ['Erfasst von', x.von],
  ] : []
  return (
    <Card title="Antwort des Kunden" id="card-va-antwort" actions={onVereinbaren ? <button type="button" className="tw-btn" onClick={onVereinbaren}>Preise vereinbaren …</button> : undefined}>
      {x?.interessent ? <MessageStrip tone="information" title="Der Kunde ist noch Interessent.">Für den Auftrag im <a className="tw-link" href={hrefFor({ page: 'partner', nummer: a.partner ?? '' })}>Kundenstamm</a> die fehlenden Angaben ergänzen.</MessageStrip> : null}
      <dl className="tw-va-angaben">
        {angaben.map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd data-tag={label === 'Vom' || undefined}>{wert}</dd></div> : null))}
      </dl>
      {x?.bestellung ? <p><a className="tw-link" href={inhaltUrl(x.bestellung.dokument, x.bestellung.version, true)} target="_blank" rel="noreferrer">Bestellung öffnen</a></p> : null}
      <ul className="tw-list-plain">
        {positionen.map((p) => p.antwort ? (
          <li key={p.id} className="tw-va-punkt">
            <StatusBadge tone={p.antwort.antwort === 'Bestellt' ? 'positive' : 'neutral'}>{p.antwort.antwort === 'Bestellt' ? 'bestellt' : 'abgesagt'}</StatusBadge>
            <span>{`Position ${p.nummer}: `}{p.antwort.antwort === 'Bestellt'
              ? `${formatNumber(p.antwort.menge ?? 0, 6).replace(/,?0+$/, '')} ${p.mengen[0]?.einheitText ?? ''} zu ${formatNumber(p.antwort.preis ?? 0)}${(p.antwort.preiseinheit ?? 1) === 1 ? '' : ` je ${jeText(p.antwort.preiseinheit ?? 1, p.mengen[0]?.einheitText ?? '')}`}`
              : [p.antwort.grund, p.antwort.text].filter(Boolean).join(': ')}
              {onZuruecknehmen && p.antwort.antwort === 'Abgesagt' && !folgtTeil(a, p) ? <> <button type="button" className="tw-link" aria-label={`Absage zu Position ${p.nummer} zurücknehmen`} onClick={() => onZuruecknehmen(p.nummer)}>Zurücknehmen</button></> : null}</span>
          </li>
        ) : null)}
      </ul>
    </Card>
  )
}
