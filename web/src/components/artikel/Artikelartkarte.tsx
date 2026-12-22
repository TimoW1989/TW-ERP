import { useEffect, useState } from 'react'
import { getNaechsteNummer, mitVorlage, nummernhinweis, type Artikel, type ArtikelFeldfehler, type ArtikelFormular, type Artikelvorlagen, type Nummernvorschau } from '../../lib/material'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'

const ARTSPALTEN = [{ kopf: 'Ziffer', mono: true }, { kopf: 'Art' }, { kopf: 'Inhalt', gedaempft: true }]

/**
 * Artikelart und Vorlage. Beim Anlegen bestimmt die Art den Nummernkreis und die Vorlage die Felder; danach ist die Art fest,
 * die Vorlage nur noch am Vorartikel (gleiche Art) oder einmalig bei Artikeln ohne Vorlage wählbar.
 */
export function Artikelartkarte({ vorlagen, form, setForm, fehler, artikel }: {
  vorlagen: Artikelvorlagen | null
  form: ArtikelFormular
  setForm: (f: (alt: ArtikelFormular) => ArtikelFormular) => void
  fehler: ArtikelFeldfehler
  /** Gesicherter Artikel; null beim Anlegen. */
  artikel: Artikel | null
}) {
  const [vorschau, setVorschau] = useState<{ art: string; stand: Nummernvorschau } | null>(null)
  const neu = artikel === null
  useEffect(() => {
    if (!neu || !form.art) return
    const ctrl = new AbortController()
    // Ohne Vorschau bleibt der allgemeine Hinweis stehen; gesichert wird trotzdem.
    getNaechsteNummer(form.art, ctrl.signal).then((stand) => setVorschau({ art: form.art, stand }), () => undefined)
    return () => ctrl.abort()
  }, [neu, form.art])

  const art = vorlagen?.arten.find((a) => a.art === form.art)
  const passende = vorlagen?.vorlagen.filter((v) => v.art === form.art) ?? []
  const vorlageFest = artikel !== null && artikel.vorlage !== null && artikel.status !== 'Vorartikel'
  const waehleArt = (wert: string) => {
    const liste = vorlagen?.vorlagen.filter((v) => v.art === wert) ?? []
    const einzige = liste.length === 1 ? liste[0] : undefined
    setForm((f) => (einzige ? mitVorlage(f, einzige) : { ...f, art: wert, vorlage: '' }))
  }
  const waehleVorlage = (kennung: string) => {
    const v = vorlagen?.vorlagen.find((x) => x.kennung === kennung)
    if (!v) return
    // Am bestehenden Artikel wechselt nur die Vorlage, die Eingaben bleiben.
    setForm((f) => (neu ? mitVorlage(f, v) : { ...f, vorlage: v.kennung }))
  }
  const hinweis = neu ? nummernhinweis(vorschau?.art === form.art ? vorschau.stand : null) : 'Fest: die Nummer stammt aus dem Kreis dieser Art.'
  const vorlagenhinweis = vorlageFest ? 'Seit der Freigabe fest.' : artikel?.status === 'Vorartikel' ? 'Bis zur Freigabe änderbar.' : artikel ? 'Einmal nachtragen; danach fest.' : art?.beschreibung

  return (
    <Card title="Art und Vorlage" id="card-mm-art">
      <div className="tw-form-grid">
        <Field id="mm-art" label="Artikelart" required={neu} error={fehler.art} hint={hinweis}>
          {neu ? (
            <Auswahlliste id="mm-art" value={form.art} aria-required="true" placeholder="Wählen …" onChange={(e) => waehleArt(e.target.value)} spalten={ARTSPALTEN}
              eintraege={vorlagen?.arten.map((a) => ({ wert: a.art, text: `${a.ziffer} ${a.bezeichnung}`, zellen: [String(a.ziffer), a.bezeichnung, a.beschreibung] })) ?? []} {...fieldAria('mm-art', fehler.art, 'hint')} />
          ) : <input id="mm-art" className="tw-input" readOnly value={`${artikel.ziffer} ${artikel.artBezeichnung}`} {...fieldAria('mm-art', fehler.art, 'hint')} />}
        </Field>
        <Field id="mm-vorlage" label="Vorlage" required={neu} error={fehler.vorlage} hint={vorlagenhinweis}>
          {vorlageFest ? <input id="mm-vorlage" className="tw-input" readOnly value={artikel.vorlageBezeichnung ?? ''} {...fieldAria('mm-vorlage', fehler.vorlage, 'hint')} />
            : <Auswahlliste id="mm-vorlage" value={form.vorlage} aria-required={neu || undefined} placeholder={form.art ? 'Wählen …' : 'Erst die Art wählen'} onChange={(e) => waehleVorlage(e.target.value)}
              eintraege={passende.map((v) => ({ wert: v.kennung, text: v.bezeichnung }))} {...fieldAria('mm-vorlage', fehler.vorlage, vorlagenhinweis)} />}
        </Field>
      </div>
    </Card>
  )
}
