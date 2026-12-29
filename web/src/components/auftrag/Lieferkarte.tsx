import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import type { Auftrag, Lieferung } from '../../lib/auftrag'
import { lieferbar, meldeLieferung, naechsteLieferung, nimmLieferungZurueck } from '../../lib/auftragAenderung'
import { formatDate, isoDate } from '../../lib/datum'
import { mitFehlerfokus } from '../../lib/fokus'
import { feldwert, parseNumber } from '../../lib/format'
import { frageText } from '../../lib/rueckfrage'
import { useUngesichert } from '../../lib/ungesichert'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'

/** Mengen, die als Nächstes hinausgehen: was am frühesten zugesagten Tag fällig ist. Alles andere bleibt leer. */
function vorbelegt(a: Auftrag): Record<string, string> {
  const offen = a.positionen.filter(lieferbar)
  const tag = (p: Auftrag['positionen'][number]) => p.einteilungen.filter((t) => !t.erledigt).map((t) => t.bestaetigterTermin ?? '9').sort()[0] ?? '9'
  const erster = offen.map(tag).sort()[0]
  return Object.fromEntries(offen.map((p) => [p.id, tag(p) === erster ? feldwert(naechsteLieferung(p)) : '']))
}

/** Lieferung von Hand melden, solange es das Modul Versand nicht gibt, und was schon hinausging. */
export function Lieferkarte({ a, melden, offen, onSchliessen, onFertig, onMelde }: {
  a: Auftrag
  /** Recht, Lieferungen zu melden. */
  melden: boolean
  /** Das Formular ist aufgeklappt. */
  offen: boolean
  onSchliessen: () => void
  onFertig: (x: Auftrag, titel: string) => void
  onMelde: (e: unknown, titel: string) => void
}) {
  const [mengen, setMengen] = useState(() => vorbelegt(a))
  const [datum, setDatum] = useState(() => isoDate(new Date()))
  const [schein, setSchein] = useState('')
  const [vermerk, setVermerk] = useState('')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [laeuft, setLaeuft] = useState(false)
  const freigeben = useUngesichert(offen && schein.trim() !== '')
  if (!offen && a.lieferungen.length === 0) return null
  const zeilen = a.positionen.filter(lieferbar)
  const sende = async () => {
    if (laeuft) return
    const gemeint = zeilen.filter((p) => mengen[p.id]?.trim())
    const hier: Record<string, string> = {}
    for (const p of gemeint) if (!(parseNumber(mengen[p.id] ?? '') > 0)) hier[p.id] = 'Bitte die gelieferte Menge als Zahl eintragen.'
    if (gemeint.length === 0) hier.zeilen = 'Bitte mindestens eine gelieferte Menge eintragen.'
    if (!schein.trim()) hier.lieferschein = 'Bitte die Nummer des Lieferscheins eintragen.'
    if (Object.keys(hier).length > 0) { mitFehlerfokus(() => setFehler(hier)); return }
    setLaeuft(true)
    try {
      const x = await meldeLieferung(a.nummer, { datum, lieferschein: schein.trim(), vermerk: vermerk.trim() || null, zeilen: gemeint.map((p) => ({ position: p.nummer, menge: parseNumber(mengen[p.id] ?? '') })) })
      freigeben()
      onFertig(x, 'Lieferung gemeldet.')
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) {
        const f = Object.fromEntries(Object.entries(e.fields).map(([k, v]) => { const i = /^zeilen\[(\d+)\]/.exec(k)?.[1]; return [i === undefined ? k : gemeint[Number(i)]?.id ?? k, v] }))
        mitFehlerfokus(() => setFehler(Object.keys(f).length > 0 ? f : { zeilen: fehlertext(e) }))
      } else onMelde(e, 'Lieferung nicht gemeldet.')
    }
    setLaeuft(false)
  }
  const nimmZurueck = async (l: Lieferung) => {
    const grund = await frageText({ titel: `Lieferung ${l.lieferschein} zurücknehmen`, text: `Position ${l.position}, ${feldwert(l.menge)}\u00A0${einheit(l.position)}: Die Menge gilt danach wieder als offen. Die Meldung bleibt durchgestrichen stehen.`, aktion: 'Zurücknehmen', feld: 'Grund', maxLength: 200 })
    if (grund === null) return
    try { onFertig(await nimmLieferungZurueck(a.nummer, l.id, grund), 'Lieferung zurückgenommen.') } catch (e) { onMelde(e, 'Nicht zurückgenommen.') }
  }
  const einheit = (nummer: number) => a.positionen.find((p) => p.nummer === nummer)?.einheitText ?? ''
  const sonst = [...new Set(Object.entries(fehler).flatMap(([k, v]) => (['datum', 'lieferschein', 'vermerk'].includes(k) ? [] : [v])))]
  return (
    <Card title="Lieferungen" id="card-vo-lieferung">
      {offen && melden ? (
        <form className="tw-form" aria-label="Lieferung melden" noValidate onSubmit={(e) => { e.preventDefault(); void sende() }}>
          <div className="tw-form-grid tw-vo-lieferkopf">
            <Field id="vo-schein" label="Lieferschein" required error={fehler.lieferschein}><input id="vo-schein" className="tw-input" maxLength={60} autoComplete="off" autoFocus aria-required value={schein} onChange={(e) => setSchein(e.target.value)} {...fieldAria('vo-schein', fehler.lieferschein)} /></Field>
            <Field id="vo-lieferdatum" label="Versendet am" error={fehler.datum}><input id="vo-lieferdatum" type="date" className="tw-input" max={isoDate(new Date())} value={datum} onChange={(e) => setDatum(e.target.value)} {...fieldAria('vo-lieferdatum', fehler.datum)} /></Field>
            <Field id="vo-liefervermerk" label="Vermerk" error={fehler.vermerk} hint={a.keineTeillieferung ? 'Der Kunde nimmt keine Teillieferung; eine Ausnahme hier begründen' : undefined}><input id="vo-liefervermerk" className="tw-input" maxLength={200} autoComplete="off" value={vermerk} onChange={(e) => setVermerk(e.target.value)} {...fieldAria('vo-liefervermerk', fehler.vermerk, a.keineTeillieferung ? 'h' : undefined)} /></Field>
          </div>
          <table className="tw-table tw-vo-liefermengen" aria-label="Gelieferte Mengen">
            <thead><tr><th scope="col">Position</th><th scope="col" className="tw-end">Offen</th><th scope="col" className="tw-end">Geliefert</th></tr></thead>
            <tbody>
              {zeilen.map((p) => (
                <tr key={p.id}>
                  <th scope="row" className="tw-cell-wrap">{`${p.nummer} ${p.bezeichnung}`}</th>
                  <td className="tw-end">{`${feldwert(p.einteilungen.reduce((s, t) => s + (t.erledigt ? 0 : Math.max(0, t.menge - t.geliefert)), 0))}\u00A0${p.einheitText}`}</td>
                  <td className="tw-end"><input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`Gelieferte Menge, Position ${p.nummer}`} aria-invalid={fehler[p.id] ? true : undefined} value={mengen[p.id] ?? ''} onChange={(e) => { const wert = e.target.value; setMengen((alt) => ({ ...alt, [p.id]: wert })) }} /></td>
                </tr>
              ))}
            </tbody>
          </table>
          {sonst.length > 0 ? <p className="tw-msg tw-msg-error" role="alert">{sonst.join(' ')}</p> : null}
          <div className="tw-vo-knoepfe">
            <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Lieferung melden</button>
            <button type="button" className="tw-btn tw-btn-transparent" onClick={onSchliessen}>Abbrechen</button>
          </div>
        </form>
      ) : null}
      {a.lieferungen.length > 0 ? (
        <ul className="tw-list-plain tw-vo-lieferungen">
          {a.lieferungen.map((l) => (
            <li key={l.id} data-tag>
              <span className={l.zurueckgenommen ? 'tw-vo-weg' : undefined}>{`${formatDate(l.datum)}: Position ${l.position}, ${feldwert(l.menge)}\u00A0${einheit(l.position)}, Lieferschein ${l.lieferschein}`}</span>
              <span className="tw-caption">{` gemeldet von ${l.von}${l.vermerk ? `, ${l.vermerk}` : ''}${l.zurueckgenommen ? `, zurückgenommen: ${l.ruecknahmegrund ?? ''}` : ''}`}</span>
              {melden && l.ruecknehmbar ? <> <button type="button" className="tw-link" aria-label={`Lieferung ${l.lieferschein}, Position ${l.position} zurücknehmen`} onClick={() => void nimmZurueck(l)}>Zurücknehmen …</button></> : null}
            </li>
          ))}
        </ul>
      ) : null}
    </Card>
  )
}
