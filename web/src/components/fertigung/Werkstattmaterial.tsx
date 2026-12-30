import type { ReactNode } from 'react'
import { einheitText, einsatztext, kgGenau, offentext, type Einsatz, type Fertigungsauftrag, type Material } from '../../lib/fertigung'
import { StatusBadge } from '../StatusBadge'

export interface Quelle { key: string; m: Material; e: Einsatz }
/** Woraus ein Rest stammen kann: jede zugeordnete Charge und jedes Material ohne Charge einmal. */
export const quellen = (a: Fertigungsauftrag): Quelle[] => {
  const alle = new Map<string, Quelle>()
  for (const m of a.material) for (const e of m.einsaetze) if (e.art === 'Einsatz') alle.set(e.charge ?? m.id, { key: e.charge ?? m.id, m, e })
  return [...alle.values()]
}
export interface Zuordnungsform { material: string | null; charge: string; menge: string; grund: string }
export const LEERE_ZUORDNUNG: Zuordnungsform = { material: null, charge: '', menge: '', grund: '' }
export interface Restform { menge: string; laengeMm: string; breiteMm: string; dickeMm: string }
export const LEERER_REST: Restform = { menge: '', laengeMm: '', breiteMm: '', dickeMm: '' }
type Fehler = Readonly<Record<string, string>>

function Eingabe({ feld, label, wert, fehler, onWert, text = false, start = false, max }: { feld: string; label: string; wert: string; fehler: Fehler; onWert: (wert: string) => void; text?: boolean; start?: boolean; max: number }) {
  return (
    <label className="tw-rm-feld">{label}
      <input className={`tw-rm-eingabe ${text ? 'tw-rm-text' : 'tw-rm-zahl'}`} inputMode={text ? undefined : 'decimal'} autoComplete="off" maxLength={max} data-materialstart={start || undefined} aria-invalid={fehler[feld] ? true : undefined} value={wert} onChange={(e) => onWert(e.target.value)} />
      {fehler[feld] ? <span className="tw-msg-error" role="alert">{fehler[feld]}</span> : null}
    </label>
  )
}

/** Was dem Auftrag zugeordnet ist; Ändern und Zurücknehmen stehen eingeklappt darunter. */
export function Materialstand({ a, laeuft, zuruecknehmbar, onEintippen, onOhneCharge, onZurueck, onAufkleber, rest }: {
  a: Fertigungsauftrag; laeuft: boolean; zuruecknehmbar: boolean; onEintippen: () => void; onOhneCharge: (m: Material) => void; onZurueck: (e: Einsatz) => void; onAufkleber: (e: Einsatz) => ReactNode; rest: ReactNode
}) {
  const gezeigt = a.material.filter((m) => m.chargenpflichtig || m.einsaetze.length > 0)
  const offen = a.material.filter((m) => m.offen > 0)
  if (a.material.length === 0) return null
  return (
    <section className="tw-rm-material" aria-label="Material">
      {gezeigt.length > 0 ? (
        <ul className="tw-list-plain">
          {gezeigt.map((m) => (
            <li key={m.id}><strong>{m.bezeichnung}</strong>
              {m.einsaetze.length === 0 ? <> <StatusBadge tone="warning">Charge fehlt</StatusBadge></> : (
                <ul className="tw-list-plain">{m.einsaetze.map((e) => (
                  <li key={e.id}>
                    {e.art === 'Rest' ? 'Rest zurück: ' : ''}{(e.art === 'Rest' ? e.restcharge : e.charge) ? <span className="tw-mono">{e.art === 'Rest' ? e.restcharge : e.charge}</span> : null}
                    {` ${[e.schmelze && e.art === 'Einsatz' ? `Schmelze ${e.schmelze}` : null, e.masse, e.masse ? kgGenau(e.masseKg) : einsatztext(e, m.zuschnitte)].filter(Boolean).join(' · ')}`}
                    {e.sperre && e.art === 'Einsatz' ? <> <StatusBadge tone="negative">Gesperrt</StatusBadge></> : null}
                    {e.aufkleberFehlt ? <> <StatusBadge tone="warning">Aufkleber fehlt</StatusBadge> {onAufkleber(e)}</> : null}
                  </li>
                ))}</ul>
              )}
            </li>
          ))}
        </ul>
      ) : null}
      {rest}
      <details className="tw-rm-andere"><summary>{gezeigt.some((m) => m.einsaetze.length > 0) ? 'Material ändern' : 'Material zuordnen'}</summary>
        <div className="tw-rm-knoepfe">
          <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={onEintippen}>Charge eintippen</button>
          {offen.filter((m) => !m.chargenpflichtig).map((m) => <button key={m.id} type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => onOhneCharge(m)}>{`${m.bezeichnung} ohne Charge`}</button>)}
          {zuruecknehmbar ? a.material.flatMap((m) => m.einsaetze).map((e) => <button key={e.id} type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => onZurueck(e)}>{`${e.art === 'Rest' ? 'Rest ' : ''}${e.restcharge ?? e.charge ?? 'ohne Charge'} zurücknehmen`}</button>)
            : a.material.some((m) => m.einsaetze.length > 0) ? <p className="tw-muted">Es sind schon Teile gemeldet. Zurücknehmen kann es jetzt nur noch der Meister.</p> : null}
        </div>
      </details>
    </section>
  )
}

/** Charge eintippen oder eine andere Menge angeben. Ohne Menge gilt der offene Bedarf. */
export function Zuordnungsformular({ a, form, fehler, laeuft, onForm, onSenden, onZurueck }: { a: Fertigungsauftrag; form: Zuordnungsform; fehler: Fehler; laeuft: boolean; onForm: (f: Zuordnungsform) => void; onSenden: () => void; onZurueck: () => void }) {
  const ohne = a.material.find((m) => m.id === form.material)
  const einziges = ohne ?? (a.material.length === 1 ? a.material[0] : undefined)
  const einheit = einziges ? (einziges.zuschnitte ? 'Zuschnitte' : einheitText(einziges.bedarfseinheit)) : null
  return (
    <form className="tw-rm-form" aria-label="Material zuordnen" noValidate onSubmit={(e) => { e.preventDefault(); onSenden() }}>
      <p className="tw-rm-frage">{ohne ? `${ohne.bezeichnung}: Wie viel gehört zu diesem Auftrag?` : 'Welche Charge ist im Einsatz?'}</p>
      <div className="tw-rm-mengen">
        {ohne ? null : <Eingabe feld="charge" label="Chargennummer" text start max={40} wert={form.charge} fehler={fehler} onWert={(charge) => onForm({ ...form, charge })} />}
        <Eingabe feld="menge" label={`Menge${einheit ? ` in ${einheit}` : ''}`} start={Boolean(ohne)} max={12} wert={form.menge} fehler={fehler} onWert={(menge) => onForm({ ...form, menge })} />
        {fehler.grund || form.grund ? <Eingabe feld="grund" label="Warum mehr?" text max={500} wert={form.grund} fehler={fehler} onWert={(grund) => onForm({ ...form, grund })} /> : null}
      </div>
      {fehler.menge ? null : <p className="tw-muted">{einziges && einziges.offen > 0 ? `Ohne Menge gilt der offene Bedarf: ${offentext(einziges)}.` : 'Ohne Menge gilt der offene Bedarf.'}</p>}
      <div className="tw-rm-knoepfe"><button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft}>Zuordnen</button><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>Zurück</button></div>
    </form>
  )
}

/** Rest zurück: Maße oder Menge, danach druckt der Aufkleber. */
export function Restformular({ a, quelle, form, fehler, laeuft, onQuelle, onForm, onSenden, onZurueck }: { a: Fertigungsauftrag; quelle: string | null; form: Restform; fehler: Fehler; laeuft: boolean; onQuelle: (key: string) => void; onForm: (f: Restform) => void; onSenden: () => void; onZurueck: () => void }) {
  const alle = quellen(a)
  const q = alle.find((x) => x.key === quelle)
  const feld = (name: keyof Restform, label: string, start = false) => <Eingabe key={name} feld={name} label={label} start={start} max={10} wert={form[name]} fehler={fehler} onWert={(wert) => onForm({ ...form, [name]: wert })} />
  return (
    <form className="tw-rm-form" aria-label="Rest zurück" noValidate onSubmit={(e) => { e.preventDefault(); onSenden() }}>
      {alle.length > 1 ? (
        <fieldset className="tw-rm-toepfe"><legend>Wovon ist der Rest? Antippen oder scannen.</legend>
          {alle.map((x) => <label key={x.key} className="tw-rm-topf"><input type="radio" name="rm-quelle" checked={x.key === quelle} onChange={() => onQuelle(x.key)} />{x.e.charge ?? x.m.bezeichnung}</label>)}
        </fieldset>
      ) : q ? <p className="tw-rm-frage">{`Rest von ${q.e.charge ? `Charge ${q.e.charge}` : q.m.bezeichnung}`}</p> : null}
      {fehler.charge ? <p className="tw-msg-error" role="alert">{fehler.charge}</p> : null}
      {q ? (
        <div className="tw-rm-mengen">
          {q.e.restart === 'platte' ? [feld('laengeMm', 'Länge in mm', true), feld('breiteMm', 'Breite in mm'), feld('dickeMm', 'Dicke in mm')]
            : q.e.restart === 'stange' ? feld('laengeMm', 'Länge in mm', true) : feld('menge', `Menge in ${q.m.zuschnitte && !q.e.charge ? 'Zuschnitten' : einheitText(q.e.resteinheit ?? q.e.einheit)}`, true)}
        </div>
      ) : null}
      <div className="tw-rm-knoepfe"><button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft || !q}>Zurücklegen und Aufkleber drucken</button><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>Zurück</button></div>
    </form>
  )
}
