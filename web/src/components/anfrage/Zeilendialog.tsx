import { useState } from 'react'
import type { Positionszeile, Zeilenpruefung } from '../../lib/anfragen'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { ZUSATZFELDER } from './TeilEntwurf'

/** Weitere Angaben einer noch nicht gesicherten Zeile (F2). „Übernehmen“ schreibt sie nur in die Zeile. */
export function Zeilendialog({ nr, werte, pruefung, verfahren, onUebernehmen, onAbbruch }: {
  nr: number
  werte: Positionszeile
  pruefung: Zeilenpruefung | undefined
  verfahren: readonly { wert: string; text: string }[]
  onUebernehmen: (neu: Positionszeile) => void
  onAbbruch: () => void
}) {
  const [f, setF] = useState<Positionszeile>(werte)
  const titel = [`Zeile ${nr}: weitere Angaben`, werte.zeichnungsnummer?.trim() || werte.bezeichnung?.trim() || null].filter(Boolean).join(', ')
  return (
    <Dialog id="an-zeilendialog" formular titel={titel} text="Gesichert wird mit der Anfrage." onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); onUebernehmen(f) }}>
        <div className="tw-form-grid">
          <Field id="an-zd-verfahren" label="Verfahren">
            <Auswahlliste id="an-zd-verfahren" value={(f.verfahren && verfahren.some((v) => v.wert === f.verfahren) ? f.verfahren : pruefung?.verfahren) ?? ''} placeholder="Aus der Bezeichnung" eintraege={verfahren} onChange={(e) => { const wert = e.target.value; setF((alt) => ({ ...alt, verfahren: wert })) }} />
          </Field>
          {ZUSATZFELDER.filter((z) => z.feld !== 'staffel' || werte.staffel?.trim()).map(({ feld, text, max, mono }) => {
            const [id, fehler] = [`an-zd-${feld}`, f[feld] === werte[feld] ? pruefung?.fehler[feld] : undefined]
            return (
              <div key={feld} className={feld === 'bemerkung' ? 'tw-field-wide' : undefined}>
                <Field id={id} label={text} error={fehler}>
                  <input id={id} className={`tw-input${mono ? ' tw-mono' : ''}`} maxLength={max} autoComplete="off" value={f[feld] ?? ''} data-startfokus={feld === 'oberflaeche' ? true : undefined} placeholder={feld === 'wunschtermin' ? 'TT.MM.JJJJ oder KW 5' : feld === 'gewicht' ? 'z. B. 1,41 kg' : undefined}
                    onChange={(e) => { const wert = e.target.value; setF((alt) => ({ ...alt, [feld]: wert })) }} {...fieldAria(id, fehler)} />
                </Field>
              </div>
            )
          })}
        </div>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized">In die Zeile übernehmen</button>
        </div>
      </form>
    </Dialog>
  )
}
