import type { Artikel, ArtikelFeldfehler, ArtikelFormular, Artikelvorlagen } from '../../lib/material'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'

/**
 * Artikelart und Vorlage eines gesicherten Artikels (MM02/MM03): die Art ist fest, die Vorlage nur noch am Vorartikel (gleiche Art)
 * oder einmalig bei Artikeln ohne Vorlage wählbar. Angelegt wird geführt (pages/ArtikelAnlegenPage).
 */
export function Artikelartkarte({ vorlagen, form, setForm, fehler, artikel }: {
  vorlagen: Artikelvorlagen | null
  form: ArtikelFormular
  setForm: (f: (alt: ArtikelFormular) => ArtikelFormular) => void
  fehler: ArtikelFeldfehler
  artikel: Artikel
}) {
  const vorlageFest = artikel.vorlage !== null && artikel.status !== 'Vorartikel'
  const hinweis = vorlageFest ? 'Seit der Freigabe fest.' : artikel.status === 'Vorartikel' ? 'Bis zur Freigabe änderbar.' : 'Einmal nachtragen; danach fest.'
  return (
    <Card title="Art und Vorlage" id="card-mm-art">
      <div className="tw-form-grid">
        <Field id="mm-art" label="Artikelart" error={fehler.art} hint="Fest: die Nummer stammt aus dem Kreis dieser Art.">
          <input id="mm-art" className="tw-input" readOnly value={`${artikel.ziffer} ${artikel.artBezeichnung}`} {...fieldAria('mm-art', fehler.art, 'hint')} />
        </Field>
        <Field id="mm-vorlage" label="Vorlage" error={fehler.vorlage} hint={hinweis}>
          {vorlageFest ? <input id="mm-vorlage" className="tw-input" readOnly value={artikel.vorlageBezeichnung ?? ''} {...fieldAria('mm-vorlage', fehler.vorlage, 'hint')} />
            // Am bestehenden Artikel wechselt nur die Vorlage, die Eingaben bleiben.
            : <Auswahlliste id="mm-vorlage" value={form.vorlage} placeholder="Wählen …" onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, vorlage: wert })) }}
              eintraege={vorlagen?.vorlagen.filter((v) => v.art === artikel.art).map((v) => ({ wert: v.kennung, text: v.bezeichnung })) ?? []} {...fieldAria('mm-vorlage', fehler.vorlage, 'hint')} />}
        </Field>
      </div>
    </Card>
  )
}
