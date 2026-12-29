import { useState } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { ADRESSART, adresszeile, sichereTeil, type Adressart, type Adresse, type Partner, type Partnerstamm } from '../../lib/partner'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { StatusBadge } from '../StatusBadge'
import { Teildialog } from './Teildialog'

const leer = (art: Adressart, land: string) => ({
  art, bezeichnung: '', empfaenger: '', strasse: '', zusatz: '', plz: '', ort: '', land, anlieferzeiten: '', fahrerhinweis: '', rechnungsEMail: '', eRechnungKennung: '', vorgabe: false, nichtMehrVerwenden: false,
})
type Formular = ReturnType<typeof leer>
const aus = (a: Adresse): Formular => ({
  art: a.art, bezeichnung: a.bezeichnung ?? '', empfaenger: a.empfaenger ?? '', strasse: a.strasse ?? '', zusatz: a.zusatz ?? '', plz: a.plz ?? '', ort: a.ort ?? '', land: a.land,
  anlieferzeiten: a.anlieferzeiten ?? '', fahrerhinweis: a.fahrerhinweis ?? '', rechnungsEMail: a.rechnungsEMail ?? '', eRechnungKennung: a.eRechnungKennung ?? '', vorgabe: a.vorgabe, nichtMehrVerwenden: a.nichtMehrVerwenden,
})

/** Adressen des Partners. Fehlt eine Rechnungs-, Liefer- oder Abholadresse, gilt die Hauptadresse; gelöscht wird keine. */
export function Adressenkarte({ partner: p, stamm, nurLesen, onPartner }: { partner: Partner; stamm: Partnerstamm | null; nurLesen: boolean; onPartner: (p: Partner, meldung: string) => void }) {
  const [offen, setOffen] = useState<Adresse | 'neu' | null>(null)
  const mehrereJeArt = (a: Adresse) => p.adressen.filter((x) => x.art === a.art && !x.nichtMehrVerwenden).length > 1
  return (
    <Card title="Adressen" id="card-bp-adressen" actions={nurLesen ? undefined : <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setOffen('neu')}>Adresse hinzufügen</button>}>
      <div className="tw-tabelle-region">
        <table className="tw-table tw-table-umbruch" aria-labelledby="card-bp-adressen">
          <thead><tr><th scope="col">Nr.</th><th scope="col">Art</th><th scope="col">Adresse</th><th scope="col">Anlieferung</th>{nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>}</tr></thead>
          <tbody>
            {p.adressen.map((a) => (
              <tr key={a.id}>
                <td>{a.nummer}</td>
                <td>
                  {ADRESSART[a.art]}
                  {a.vorgabe && mehrereJeArt(a) ? <> <StatusBadge tone="information">Vorgabe</StatusBadge></> : null}
                  {a.nichtMehrVerwenden ? <> <StatusBadge tone="neutral">nicht mehr verwenden</StatusBadge></> : null}
                </td>
                <td className="tw-cell-wrap">{[a.bezeichnung, a.empfaenger].filter(Boolean).map((t) => `${t ?? ''}: `).join('')}{adresszeile(a)}</td>
                <td className="tw-cell-wrap">{[a.anlieferzeiten, a.fahrerhinweis].filter(Boolean).join(' · ') || '–'}</td>
                {nurLesen ? null : <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Adresse ${a.nummer} ändern`} onClick={() => setOffen(a)}>Ändern</button></td>}
              </tr>
            ))}
            {p.adressen.length === 0 ? <tr><td colSpan={nurLesen ? 4 : 5} className="tw-muted">Noch keine Adresse. Für ein Angebot genügt der Ort, für Auftrag und Rechnung braucht es Straße, PLZ und Ort.</td></tr> : null}
          </tbody>
        </table>
      </div>
      {offen ? <Adressdialog partner={p} adresse={offen === 'neu' ? null : offen} stamm={stamm} onAbbruch={() => setOffen(null)} onFertig={(neu) => { setOffen(null); onPartner(neu, offen === 'neu' ? 'Adresse angelegt.' : `Adresse ${offen.nummer} gesichert.`) }} /> : null}
    </Card>
  )
}

function Adressdialog({ partner: p, adresse, stamm, onFertig, onAbbruch }: { partner: Partner; adresse: Adresse | null; stamm: Partnerstamm | null; onFertig: (p: Partner) => void; onAbbruch: () => void }) {
  const darf = useDarf()
  const hatHaupt = p.adressen.some((a) => a.art === 'Haupt' && !a.nichtMehrVerwenden && a.id !== adresse?.id)
  const [f, setF] = useState<Formular>(() => (adresse ? aus(adresse) : leer(hatHaupt ? 'Liefer' : 'Haupt', p.land)))
  const setze = (feld: keyof Formular) => (e: { target: { value: string } }) => { const wert = e.target.value; setF((x) => ({ ...x, [feld]: wert })) }
  const lieferung = f.art === 'Liefer' || f.art === 'Haupt'
  const rechnung = (f.art === 'Rechnung' || f.art === 'Haupt') && p.rollen.some((r) => r.rolle === 'Kunde') && darf('partner.konditionen.sehen')
  return (
    <Teildialog id="bp-adresse" titel={adresse ? `Adresse ${adresse.nummer} ändern` : 'Adresse hinzufügen'} onAbbruch={onAbbruch} onFertig={onFertig} onSichern={() => sichereTeil(p, 'adressen', adresse?.id ?? null, { ...f, version: adresse?.version ?? 0 })}>
      {(fehler) => {
        const feld = (name: keyof Formular, label: string, max: number, mehr: { wide?: boolean; hint?: string; start?: boolean; required?: boolean } = {}) => (
          <Field id={`ad-${name}`} label={label} wide={mehr.wide} required={mehr.required} error={fehler[name]} hint={mehr.hint}>
            <input id={`ad-${name}`} className="tw-input" value={String(f[name])} maxLength={max} autoComplete="off" data-startfokus={mehr.start || undefined} aria-required={mehr.required || undefined} onChange={setze(name)} {...fieldAria(`ad-${name}`, fehler[name], mehr.hint)} />
          </Field>
        )
        return (
          <>
            <div className="tw-form-grid">
              <Field id="ad-art" label="Art" required error={fehler.art}>
                <Auswahlliste id="ad-art" value={f.art} onChange={setze('art')} eintraege={stamm?.adressarten ?? []} {...fieldAria('ad-art', fehler.art)} />
              </Field>
              {feld('bezeichnung', 'Bezeichnung', 60, { hint: 'z. B. Werk 2; nur bei mehreren nötig' })}
              {feld('strasse', 'Straße und Hausnummer', 80, { wide: true, start: true })}
              {feld('plz', 'PLZ', 12)}
              {feld('ort', 'Ort', 60, { required: true })}
              <Field id="ad-land" label="Land" error={fehler.land}>
                <Auswahlliste id="ad-land" filter value={f.land} onChange={setze('land')} eintraege={stamm?.laender ?? []} {...fieldAria('ad-land', fehler.land)} />
              </Field>
              {feld('zusatz', 'Zusatz', 80)}
              {f.art === 'Haupt' ? null : feld('empfaenger', 'Abweichender Empfänger', 80, { wide: true })}
              {lieferung ? feld('anlieferzeiten', 'Anlieferzeiten', 200, { wide: true }) : null}
              {lieferung ? feld('fahrerhinweis', 'Hinweis für den Fahrer', 200, { wide: true }) : null}
              {rechnung ? feld('rechnungsEMail', 'E-Mail für Rechnungen', 120) : null}
              {rechnung ? feld('eRechnungKennung', 'Kennung E-Rechnung', 50, { hint: 'z. B. Leitweg-ID' }) : null}
            </div>
            <div className="tw-checks">
              {f.art === 'Haupt' ? null : <label className="tw-check"><input type="checkbox" checked={f.vorgabe} onChange={(e) => { const angehakt = e.target.checked; setF((x) => ({ ...x, vorgabe: angehakt })) }} />{`Vorgabe unter den ${ADRESSART[f.art]}n`}</label>}
              {adresse ? <label className="tw-check"><input type="checkbox" checked={f.nichtMehrVerwenden} onChange={(e) => { const angehakt = e.target.checked; setF((x) => ({ ...x, nichtMehrVerwenden: angehakt })) }} />nicht mehr verwenden</label> : null}
            </div>
          </>
        )
      }}
    </Teildialog>
  )
}
