import { useState } from 'react'
import { fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { adresszeile, anonymisiere, sichereTeil, textZu, type Ansprechpartner, type Partner, type Partnerstamm } from '../../lib/partner'
import { bestaetige } from '../../lib/rueckfrage'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { StatusBadge } from '../StatusBadge'
import { Teildialog } from './Teildialog'

const leer = () => ({ name: '', telefon: '', mobil: '', eMail: '', sprache: '', adresse: '', bemerkung: '', inaktiv: false, aufgaben: [] as string[], vorgabeFuer: [] as string[] })
type Formular = ReturnType<typeof leer>
type Textfeld = 'name' | 'telefon' | 'mobil' | 'eMail' | 'bemerkung'

/** Ansprechpartner mit geschäftlichen Kontaktdaten; erscheint nur mit Feldrecht. Ausgeschiedene werden inaktiv; erst dann lassen sie sich anonymisieren (nicht umkehrbar). */
export function Ansprechpartnerkarte({ partner: p, stamm, nurLesen, onPartner, onFehler }: {
  partner: Partner
  stamm: Partnerstamm | null
  nurLesen: boolean
  onPartner: (p: Partner, meldung: string) => void
  onFehler: (text: string) => void
}) {
  const darf = useDarf()
  const [offen, setOffen] = useState<Ansprechpartner | 'neu' | null>(null)
  const personen = p.ansprechpartner
  if (!personen) return null
  const loesche = async (a: Ansprechpartner) => {
    if (!(await bestaetige({
      titel: `${a.name} anonymisieren?`, aktion: 'Anonymisieren',
      text: 'Name, Kontaktdaten und ihre Werte im Änderungsprotokoll werden gelöscht. Das lässt sich nicht rückgängig machen. Vorher prüfen, ob eine Aufbewahrungsfrist entgegensteht.',
    }))) return
    try { onPartner(await anonymisiere(p, a), `Ansprechpartner ${a.nummer} anonymisiert.`) } catch (e) { onFehler(fehlertext(e)) }
  }
  const anonym = darf('partner.stamm.loeschen')
  const aktionen = !nurLesen
  return (
    <Card title="Ansprechpartner" id="card-bp-personen" actions={nurLesen ? undefined : <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setOffen('neu')}>Ansprechpartner hinzufügen</button>}>
      <div className="tw-tabelle-region">
        <table className="tw-table tw-table-umbruch" aria-labelledby="card-bp-personen">
          <thead><tr><th scope="col">Name</th><th scope="col">Aufgabe</th><th scope="col">Telefon</th><th scope="col">E-Mail</th><th scope="col">Empfänger für</th>{aktionen ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
          <tbody>
            {personen.map((a) => (
              <tr key={a.id}>
                <td className="tw-cell-wrap">{a.name}{a.inaktiv ? <> <StatusBadge tone="neutral">inaktiv</StatusBadge></> : null}</td>
                <td className="tw-cell-wrap">{a.aufgaben.map((x) => textZu(stamm?.aufgaben, x)).join(', ') || '–'}</td>
                <td className="tw-nowrap">{[a.telefon, a.mobil].filter(Boolean).map((t, i) => <span key={t}>{i > 0 ? <br /> : null}<a className="tw-link" href={`tel:${(t ?? '').replace(/[^\d+]/g, '')}`}>{t}</a></span>)}{a.telefon || a.mobil ? null : '–'}</td>
                <td className="tw-cell-wrap">{a.eMail ? <a className="tw-link" href={`mailto:${a.eMail}`}>{a.eMail}</a> : '–'}</td>
                <td className="tw-cell-wrap">{a.vorgabeFuer.map((x) => textZu(stamm?.belege, x)).join(', ') || '–'}</td>
                {aktionen ? (
                  <td className="tw-end tw-nowrap">
                    {a.anonymisiertAm ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${a.name} ändern`} onClick={() => setOffen(a)}>Ändern</button>}
                    {anonym && a.inaktiv && !a.anonymisiertAm ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${a.name} anonymisieren`} onClick={() => void loesche(a)}>Anonymisieren</button> : null}
                  </td>
                ) : null}
              </tr>
            ))}
            {personen.length === 0 ? <tr><td colSpan={aktionen ? 6 : 5} className="tw-muted">Noch kein Ansprechpartner.</td></tr> : null}
          </tbody>
        </table>
      </div>
      {offen ? <Persondialog partner={p} person={offen === 'neu' ? null : offen} stamm={stamm} onAbbruch={() => setOffen(null)} onFertig={(neu) => { setOffen(null); onPartner(neu, offen === 'neu' ? 'Ansprechpartner angelegt.' : 'Ansprechpartner gesichert.') }} /> : null}
    </Card>
  )
}

function Persondialog({ partner: p, person, stamm, onFertig, onAbbruch }: { partner: Partner; person: Ansprechpartner | null; stamm: Partnerstamm | null; onFertig: (p: Partner) => void; onAbbruch: () => void }) {
  const [f, setF] = useState<Formular>(() => (person ? {
    name: person.name, telefon: person.telefon ?? '', mobil: person.mobil ?? '', eMail: person.eMail ?? '', sprache: person.sprache ?? '', adresse: person.adresse === null ? '' : String(person.adresse), bemerkung: person.bemerkung ?? '',
    inaktiv: person.inaktiv, aufgaben: person.aufgaben, vorgabeFuer: person.vorgabeFuer,
  } : leer()))
  const setze = (feld: Textfeld | 'sprache' | 'adresse') => (e: { target: { value: string } }) => { const wert = e.target.value; setF((x) => ({ ...x, [feld]: wert })) }
  const schalte = (feld: 'aufgaben' | 'vorgabeFuer', wert: string) => setF((x) => ({ ...x, [feld]: x[feld].includes(wert) ? x[feld].filter((w) => w !== wert) : [...x[feld], wert] }))
  const haken = (feld: 'aufgaben' | 'vorgabeFuer', titel: string, werte: { wert: string; text: string }[]) => (
    <fieldset className="tw-fieldset">
      <legend className="tw-label">{titel}</legend>
      <div className="tw-checks">{werte.map((w) => <label key={w.wert} className="tw-check"><input type="checkbox" checked={f[feld].includes(w.wert)} onChange={() => schalte(feld, w.wert)} />{w.text}</label>)}</div>
    </fieldset>
  )
  return (
    <Teildialog id="bp-person" titel={person ? 'Ansprechpartner ändern' : 'Ansprechpartner hinzufügen'} onAbbruch={onAbbruch} onFertig={onFertig}
      onSichern={() => sichereTeil(p, 'ansprechpartner', person?.id ?? null, { ...f, sprache: f.sprache || null, adresse: f.adresse ? Number(f.adresse) : null, version: person?.version ?? 0 })}>
      {(fehler) => {
        const feld = (name: Textfeld, label: string, max: number, mehr: { wide?: boolean; hint?: string; start?: boolean } = {}) => (
          <Field id={`ap-${name}`} label={label} wide={mehr.wide} required={name === 'name'} error={fehler[name]} hint={mehr.hint}>
            <input id={`ap-${name}`} className="tw-input" value={f[name]} maxLength={max} autoComplete="off" data-startfokus={mehr.start || undefined} aria-required={name === 'name' || undefined} onChange={setze(name)} {...fieldAria(`ap-${name}`, fehler[name], mehr.hint)} />
          </Field>
        )
        return (
          <>
            <div className="tw-form-grid">
              {feld('name', 'Name', 80, { wide: true, start: true })}
              {feld('telefon', 'Telefon', 40)}
              {feld('mobil', 'Mobil', 40)}
              {feld('eMail', 'E-Mail', 120, { wide: true })}
            </div>
            {haken('aufgaben', 'Aufgabe', stamm?.aufgaben ?? [])}
            {haken('vorgabeFuer', 'Empfänger vorbelegen für', stamm?.belege ?? [])}
            <div className="tw-form-grid">
              <Field id="ap-adresse" label="Sitzt an" error={fehler.adresse}>
                <Auswahlliste id="ap-adresse" leer="–" value={f.adresse} onChange={setze('adresse')} eintraege={p.adressen.map((a) => ({ wert: String(a.nummer), text: `${a.nummer} · ${a.bezeichnung ?? adresszeile(a)}` }))} {...fieldAria('ap-adresse', fehler.adresse)} />
              </Field>
              <Field id="ap-sprache" label="Sprache" error={fehler.sprache}>
                <Auswahlliste id="ap-sprache" leer="wie Partner" value={f.sprache} onChange={setze('sprache')} eintraege={stamm?.sprachen ?? []} {...fieldAria('ap-sprache', fehler.sprache)} />
              </Field>
              {feld('bemerkung', 'Bemerkung', 200, { wide: true, hint: 'Nur Geschäftliches, keine privaten Angaben' })}
            </div>
            {person ? <label className="tw-check"><input type="checkbox" checked={f.inaktiv} onChange={(e) => { const angehakt = e.target.checked; setF((x) => ({ ...x, inaktiv: angehakt })) }} />inaktiv (für neue Belege nicht wählbar)</label> : null}
          </>
        )
      }}
    </Teildialog>
  )
}
