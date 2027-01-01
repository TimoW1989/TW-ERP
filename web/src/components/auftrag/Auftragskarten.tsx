import { useEffect, useState } from 'react'
import { VERSANDWEG, type Versandweg } from '../../lib/angebot'
import { ApiError, fehlertext } from '../../lib/api'
import { freigabezeilen, getTerminlast, meldeVersand, WARTESTELLE, type Auftrag, type OffenerPunkt, type Wochenlast } from '../../lib/auftrag'
import { formatDate, formatTag } from '../../lib/datum'
import { inhaltUrl } from '../../lib/dokumente'
import { feldwert, formatNumber } from '../../lib/format'
import { geldText } from '../../lib/preise'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { Aenderungsliste } from './Aenderungsvergleich'

const WEGE = (Object.keys(VERSANDWEG) as Versandweg[]).map((w) => ({ wert: w, text: VERSANDWEG[w] }))

/** Summe mit Zuschlägen und Freigabe; nur mit dem Recht auf Preise. */
export function Summenkarte({ a, rechnet, fehler }: { a: Auftrag; rechnet: boolean; fehler: string | null }) {
  const zuschlaege = a.zuschlaege ?? []
  return (
    <Card title="Summe" id="card-vo-summe">
      <div className="tw-va-summe" aria-busy={rechnet || undefined} aria-live="polite">
        <p className="tw-vk-preis"><strong>{a.netto == null ? '–' : geldText(a.netto, a.waehrung)}</strong></p>
        {zuschlaege.length > 0 ? (
          <dl className="tw-va-zuschlaege">
            {a.warenwert == null ? null : <div><dt>Summe der Positionen</dt><dd>{formatNumber(a.warenwert)}</dd></div>}
            {zuschlaege.map((z) => <div key={`${z.position ?? ''}${z.text}`}><dt>{z.position === null ? z.text : `Position ${z.position}: ${z.text}`}</dt><dd>{formatNumber(z.betrag)}</dd></div>)}
          </dl>
        ) : null}
        {a.zuschlaegeVerdeckt ? <p className="tw-caption">Enthält einen Zuschlag aus den Bedingungen des Kunden; Einzelheiten brauchen das Recht auf Konditionen.</p> : null}
        {a.steuer != null && a.endbetrag != null ? <p>{`+ ${feldwert(a.steuersatz)}\u00A0% Umsatzsteuer ${formatNumber(a.steuer)} = `}<strong>{geldText(a.endbetrag, a.waehrung)}</strong></p>
          : a.netto == null ? <p>Die Summe steht da, sobald alle Preise feststehen.</p> : <p className="tw-caption">netto, ohne Umsatzsteuer</p>}
        {fehler ? <p className="tw-msg tw-msg-error" role="status">Noch nicht gerechnet: {fehler}</p> : null}
      </div>
      {a.freigabepflichtig && a.rueckgabeVon ? <MessageStrip tone="warning" title={`${a.rueckgabeVon} hat die Freigabe zurückgegeben.`}>{a.rueckgabegrund ?? ''}</MessageStrip> : null}
      {a.freigabepflichtig ? <MessageStrip tone="warning" title="Eine zweite Person muss freigeben.">{a.darfFreigeben ? <ul className="tw-list-plain">{freigabezeilen(a).map((z) => <li key={z}>{z}</li>)}</ul> : `${(a.freigabegruende ?? []).join('; ')}.`}</MessageStrip>
        : a.freigabeVon ? <p className="tw-caption">{`Freigegeben von ${a.freigabeVon}${a.freigabeAm ? ` am ${formatTag(a.freigabeAm)}` : ''}`}</p> : null}
    </Card>
  )
}

/** Alles, was der Bestätigung im Weg steht, mit Sprung dorthin, wo es sich erledigen lässt. */
export function Offenkarte({ a, onSpringe }: { a: Auftrag; onSpringe: (o: OffenerPunkt) => void }) {
  if (a.status !== 'Erfasst') return null
  return (
    <Card title="Offen vor der Bestätigung" id="card-vo-offen">
      {a.offen.length === 0 ? <p>{`Nichts mehr offen. Der ${a.art === 'Rahmen' ? 'Rahmen' : 'Auftrag'} lässt sich bestätigen.`}</p> : (
        <ul className="tw-list-plain tw-vo-offen">
          {a.offen.map((o) => (
            <li key={`${o.position ?? ''}${o.text}`}>
              {o.sprungziel?.startsWith('#/') ? <a className="tw-link" href={o.sprungziel}>{o.text}</a> : o.feld ? <button type="button" className="tw-link" onClick={() => onSpringe(o)}>{o.text}</button> : o.text}
              <span className="tw-caption">{WARTESTELLE[o.bei]}</span>
            </li>
          ))}
        </ul>
      )}
      {a.hinweise.length > 0 ? <><h3 className="tw-label">Hinweise</h3><ul className="tw-list-plain">{a.hinweise.map((h) => <li key={h}>{h}</li>)}</ul></> : null}
    </Card>
  )
}

/** Ausgegebene Auftragsbestätigungen. Solange die neueste nicht gemeldet ist, steht der Versand gleich hier: Weg und Empfänger sind vorbelegt. */
export function Bestaetigungskarte({ a, melden, betont, onFertig }: { a: Auftrag; melden: boolean; betont: boolean; onFertig: (x: Auftrag) => void }) {
  const neueste = a.bestaetigungen[0]
  const [weg, setWeg] = useState<Versandweg>('EMail')
  const [eigener, setEigener] = useState<string | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  if (!neueste) return null
  const empfaenger = eigener ?? (weg === 'EMail' ? a.ansprechpartnerEMail : a.ansprechpartner) ?? ''
  const sende = async () => {
    if (laeuft) return
    setLaeuft(true)
    setFehler(null)
    try { onFertig(await meldeVersand(a, weg, empfaenger)) } catch (e) { setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e)) }
    setLaeuft(false)
  }
  return (
    <Card title="Auftragsbestätigung" id="card-vo-bestaetigung">
      <ul className="tw-list-plain">
        {a.bestaetigungen.map((b) => (
          <li key={b.nummer} className="tw-va-version">
            <span>{b.beleg ? <a className="tw-link" href={inhaltUrl(b.beleg.dokument, b.beleg.version, true)} target="_blank" rel="noreferrer">{`Version ${b.nummer} vom ${formatDate(b.datum)}`}</a> : `Version ${b.nummer} vom ${formatDate(b.datum)}`}</span>
            <StatusBadge tone={b.versendetAm ? 'positive' : 'warning'}>{b.versendetAm ? 'versendet' : 'nicht versendet'}</StatusBadge>
            <span className="tw-caption" data-tag>{`Ausgegeben ${formatTag(b.ausgegebenAm)} von ${b.ausgegebenVon}${b.versendetAm && b.versandweg ? `, versendet ${formatTag(b.versendetAm)} (${VERSANDWEG[b.versandweg]}${b.versandempfaenger ? ` an ${b.versandempfaenger}` : ''})` : ''}`}</span>
            {b.aenderungen.length > 0 ? <details className="tw-vo-aenderungen"><summary>{`Geändert gegenüber Version ${b.nummer - 1}`}</summary><Aenderungsliste titel={`Änderungen in Version ${b.nummer}`} zeilen={b.aenderungen} waehrung={a.waehrung} einheit={(k) => a.positionen.find((p) => p.einheit === k)?.einheitText ?? k} /></details> : null}
          </li>
        ))}
      </ul>
      {melden && !neueste.versendetAm ? (
        <form className="tw-form tw-vo-versand" noValidate onSubmit={(e) => { e.preventDefault(); void sende() }}>
          <p className="tw-caption">Das Programm verschickt nichts. „Versendet“ erst melden, wenn das PDF unterwegs ist.</p>
          {fehler ? <MessageStrip tone="negative" title="Nicht gemeldet.">{fehler}</MessageStrip> : null}
          <Field id="vo-weg" label="Weg"><Auswahlliste id="vo-weg" value={weg} eintraege={WEGE} onChange={(e) => setWeg(e.target.value as Versandweg)} /></Field>
          <Field id="vo-empfaenger" label="Empfänger"><input id="vo-empfaenger" className="tw-input" maxLength={200} autoComplete="off" value={empfaenger} onChange={(e) => setEigener(e.target.value)} /></Field>
          <button type="submit" className={`tw-btn${betont ? ' tw-btn-emphasized' : ''}`} disabled={laeuft}>Versendet</button>
        </form>
      ) : null}
    </Card>
  )
}

/** Wie viele Lieferungen je Woche schon zugesagt sind: Anhalt für die Zusage, keine Kapazitätsprüfung. */
export function Terminlastkarte({ stand }: { stand: number }) {
  const [last, setLast] = useState<Wochenlast[] | 'fehler' | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getTerminlast(ctrl.signal).then(setLast, () => { if (!ctrl.signal.aborted) setLast('fehler') })
    return () => ctrl.abort()
  }, [stand])
  const belegt = Array.isArray(last) ? last.filter((w) => w.termine > 0) : []
  return (
    <Card title="Schon zugesagt" id="card-vo-last">
      {belegt.length === 0 ? <p>{last === null ? 'Wird geladen …' : last === 'fehler' ? 'Die zugesagten Termine lassen sich gerade nicht lesen.' : 'In den nächsten Wochen ist noch nichts zugesagt.'}</p> : (
        <dl className="tw-va-zuschlaege">
          {belegt.map((w) => <div key={w.montag}><dt data-tag>{`KW ${w.woche} ab ${formatDate(w.montag)}`}</dt><dd>{w.termine === 1 ? '1 Lieferung' : `${w.termine} Lieferungen`}</dd></div>)}
        </dl>
      )}
    </Card>
  )
}
