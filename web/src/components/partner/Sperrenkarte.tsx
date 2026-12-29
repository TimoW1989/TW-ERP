import { useState } from 'react'
import { fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { formatTag } from '../../lib/datum'
import { hebeSperreAuf, sichereTeil, sperrzeile, wirkungstexte, type Partner, type Partnerstamm, type Sperre } from '../../lib/partner'
import { hrefFor } from '../../lib/router'
import { frageText } from '../../lib/rueckfrage'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { StatusBadge } from '../StatusBadge'
import { Partnerwahl } from './Partnerwahl'
import { Teildialog } from './Teildialog'

/** Sperren mit Grund (nur mit Feldrecht) und ihrer Wirkung; setzen und aufheben mit eigenem Recht. */
export function Sperrenkarte({ partner: p, stamm, nurLesen, onPartner, onFehler }: { partner: Partner; stamm: Partnerstamm | null; nurLesen: boolean; onPartner: (p: Partner, meldung: string) => void; onFehler: (text: string) => void }) {
  const darf = useDarf()
  const [offen, setOffen] = useState(false)
  const pflegen = !nurLesen && darf('partner.sperre.setzen')
  const hebeAuf = async (s: Sperre) => {
    const grund = await frageText({ titel: `${s.artText} aufheben?`, aktion: 'Aufheben', ton: 'normal', feld: 'Grund' })
    if (grund === null) return
    try { onPartner(await hebeSperreAuf(p, s, grund), `${s.artText}: aufgehoben.`) } catch (e) { onFehler(fehlertext(e)) }
  }
  return (
    <Card title="Sperren" id="card-bp-sperren" actions={pflegen ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" onClick={() => setOffen(true)}>Sperren</button> : undefined}>
      {p.sperren.length === 0 ? <p className="tw-muted">Nicht gesperrt.</p> : (
        <ul className="tw-list-plain" aria-label="Sperren">
          {p.sperren.map((s) => (
            <li key={s.id} className="tw-bp-vorgabe">
              <div>
                <StatusBadge tone={s.wirksam ? 'negative' : 'neutral'}>{s.wirksam ? s.artText : `${s.artText} (abgelaufen)`}</StatusBadge>
                {sperrzeile(s, stamm) ? <div>{sperrzeile(s, stamm)}</div> : null}
                <div className="tw-caption">{`seit ${formatTag(s.gesetztAm)} · ${s.gesetztVon}`}</div>
              </div>
              {pflegen ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${s.artText} aufheben`} onClick={() => void hebeAuf(s)}>Aufheben</button> : null}
            </li>
          ))}
        </ul>
      )}
      {wirkungstexte(p.wirkungen).length > 0 ? (
        <>
          <ul className="tw-punkte tw-card-note" aria-label="Wirkung der Sperren">{wirkungstexte(p.wirkungen).map((t) => <li key={t}>{t}</li>)}</ul>
          <p className="tw-caption">Das Angebot prüft das bereits. Auftrag, Versand und Einkauf prüfen es, sobald es sie gibt. Gesperrte Stammsätze sind in neuen Vorgängen nicht wählbar.</p>
        </>
      ) : null}
      {p.ersetztDurch ? <p className="tw-card-note">Ersetzt durch <a className="tw-link tw-mono" href={hrefFor({ page: 'partner', nummer: p.ersetztDurch })}>{p.ersetztDurch}</a></p> : null}
      {offen ? <Sperrdialog partner={p} stamm={stamm} onAbbruch={() => setOffen(false)} onFertig={(neu) => { setOffen(false); onPartner(neu, 'Sperre gesetzt.') }} /> : null}
    </Card>
  )
}

function Sperrdialog({ partner: p, stamm, onFertig, onAbbruch }: { partner: Partner; stamm: Partnerstamm | null; onFertig: (p: Partner) => void; onAbbruch: () => void }) {
  const kunde = p.rollen.some((r) => r.rolle === 'Kunde')
  const lieferant = p.rollen.some((r) => r.rolle !== 'Kunde')
  const arten = (stamm?.sperren ?? []).filter((s) => !p.sperren.some((x) => x.art === s.wert && x.wirksam) && (s.wert === 'Stammsatzsperre' || (s.wert === 'Bestellsperre' ? lieferant : kunde)))
  const [f, setF] = useState({ art: arten[0]?.wert ?? '', sperrgrund: '', sperrtext: '', bis: '', ersetztDurch: '' })
  const setze = (feld: keyof typeof f) => (e: { target: { value: string } }) => { const wert = e.target.value; setF((x) => ({ ...x, [feld]: wert })) }
  return (
    <Teildialog id="bp-sperre" titel={`${p.kurzname} sperren`} aktion="Sperren" negativ onAbbruch={onAbbruch} onFertig={onFertig}
      onSichern={() => sichereTeil(p, 'sperren', null, { art: f.art || null, sperrgrund: f.sperrgrund || null, sperrtext: f.sperrtext, bis: f.bis || null, ersetztDurch: f.art === 'Stammsatzsperre' ? f.ersetztDurch : null })}>
      {(fehler) => (
        <div className="tw-form-grid">
          <Field id="sp-art" label="Sperre" required error={fehler.art}>
            <Auswahlliste id="sp-art" value={f.art} onChange={setze('art')} eintraege={arten} {...fieldAria('sp-art', fehler.art)} />
          </Field>
          <Field id="sp-sperrgrund" label="Grund" required error={fehler.sperrgrund}>
            <Auswahlliste id="sp-sperrgrund" value={f.sperrgrund} placeholder="wählen" onChange={setze('sperrgrund')} eintraege={stamm?.sperrgruende ?? []} {...fieldAria('sp-sperrgrund', fehler.sperrgrund)} />
          </Field>
          <Field id="sp-sperrtext" label="Text" wide error={fehler.sperrtext}>
            <input id="sp-sperrtext" className="tw-input" value={f.sperrtext} maxLength={200} autoComplete="off" onChange={setze('sperrtext')} {...fieldAria('sp-sperrtext', fehler.sperrtext)} />
          </Field>
          <Field id="sp-bis" label="Bis einschließlich" error={fehler.bis} hint="Leer = bis zum Aufheben">
            <input id="sp-bis" className="tw-input" type="date" value={f.bis} onChange={setze('bis')} {...fieldAria('sp-bis', fehler.bis, 'hint')} />
          </Field>
          {f.art === 'Stammsatzsperre' ? <Partnerwahl id="sp-ersetztDurch" label="Ersetzt durch" anlegen={false} value={f.ersetztDurch} error={fehler.ersetztDurch} hint="Auskünfte führen dann zum Nachfolger" onChange={(n) => setF((x) => ({ ...x, ersetztDurch: n }))} /> : null}
        </div>
      )}
    </Teildialog>
  )
}
