import { useState } from 'react'
import { bildetBezeichnung } from '../../../lib/artikelanlage'
import { einordnungText } from '../../../lib/einordnung'
import { feldregel, INDEXSTATUS, type ArtikelIndex } from '../../../lib/material'
import { Auswahlliste } from '../../Auswahlliste'
import { Card } from '../../Card'
import { Field, fieldAria } from '../../Field'
import { MessageStrip } from '../../MessageStrip'
import { Artikelfeld, type Feldkontext, type Feldname } from '../Artikelfelder'

/** Reihenfolge der Felder: erst was der Artikel ist (Form, Maße, Zeichnung), dann Gewicht, Gebinde und Nummern. */
const MERKMALE: readonly Feldname[] = ['form', 'ausgangsartikel', 'masse', 'endstaerke', 'dickentoleranzMm', 'kantenausfuehrung', 'oberflaeche', 'metergewicht', 'zeichnungsnummer']
const WEITERE: readonly Feldname[] = ['kunde', 'kundenSachnummer', 'stueckgewichtKg', 'gebinde', 'hersteller', 'herstellerTeilenummer', 'dichteGcm3']
/** Meist Kann-Felder: Sie stehen hinter der Bezeichnung, damit der Tastaturweg zur Nummer kurz bleibt. */
const FUER_BELEGE: readonly Feldname[] = ['zustand', 'ausfuehrung', 'norm', 'beschichtung', 'farbton', 'glanzgrad']

/** Hat die Vorlage überhaupt eigene Angaben (Dienstleistungen nicht)? */
const hatMerkmale = (k: Feldkontext): boolean =>
  k.form.vorlage === 'zuschnitt' || ['form', 'zeichnungsnummer', 'stueckgewichtKg', 'herstellerTeilenummer', 'dichteGcm3'].some((f) => !['Entfaellt', 'Fest'].includes(feldregel(k.vorlage, f)))

/** Gebinde gibt es bei Rohstoff, Handelsware und Hilfsstoff (Konzept Artikelanlage 3.2). */
const mitGebinde = (k: Feldkontext): boolean => ['Rohstoff', 'Handelsware', 'Hilfsstoff'].includes(k.form.art)

/** Schritt 3: nur die Felder der Vorlage, dazu Bezeichnung und Einheiten. `indexwahl` nur am Vorartikel. */
export function Angabenschritt({ k, indexwahl }: { k: Feldkontext; indexwahl: Indexwahl | null }) {
  const platte = k.platte
  return (
    <>
      {hatMerkmale(k) ? (
        <Card title={k.vorlage?.bezeichnung ?? 'Angaben'} id="card-aa-merkmale">
          <div className="tw-form-grid">
            {MERKMALE.map((name) => <Artikelfeld key={name} name={name} k={k} />)}
            {indexwahl ? <Indexfeld wahl={indexwahl} /> : <Artikelfeld name="zeichnungsindex" k={k} />}
            {WEITERE.filter((name) => name !== 'gebinde' || mitGebinde(k)).map((name) => <Artikelfeld key={name} name={name} k={k} />)}
          </div>
        </Card>
      ) : null}
      {platte ? (
        <MessageStrip tone="information" title="Von der Platte übernommen:">
          {[platte.werkstoffKurzname ?? platte.werkstoffBezeichnung, platte.sorte && `Sorte ${platte.sorte}`, platte.farbe && `Farbe ${platte.farbe}`, platte.masskurz, einordnungText(platte.rezyklat)].filter(Boolean).join(' · ')}
        </MessageStrip>
      ) : null}
      <Card title="Bezeichnung und Einheiten" id="card-aa-grund">
        <div className="tw-form-grid">
          <Bezeichnungsfeld k={k} />
          {(['basiseinheit', 'lagereinheit', 'einkaufseinheit', 'verkaufseinheit', 'chargenpflichtig'] as const).map((name) => <Artikelfeld key={name} name={name} k={k} />)}
        </div>
      </Card>
      {FUER_BELEGE.some((f) => !['Entfaellt', 'Fest'].includes(feldregel(k.vorlage, f))) ? (
        <Card title="Angaben für Belege" id="card-aa-belege">
          <div className="tw-form-grid">{FUER_BELEGE.map((name) => <Artikelfeld key={name} name={name} k={k} />)}</div>
        </Card>
      ) : null}
      {k.fehler.einheiten && k.form.form !== 'Profil' ? <MessageStrip tone="negative">{k.fehler.einheiten}</MessageStrip> : null}
    </>
  )
}

/**
 * Bezeichnung: zeigt den Vorschlag aus den Angaben und folgt ihm, bis jemand etwas anderes einträgt. Ein geleertes Feld nimmt beim
 * Verlassen wieder den Vorschlag.
 */
function Bezeichnungsfeld({ k }: { k: Feldkontext }) {
  const [geleert, setGeleert] = useState(false)
  const vorschlag = k.vorschau?.bezeichnungsvorschlag ?? ''
  const eigene = k.form.bezeichnung !== ''
  const abweichend = eigene && vorschlag !== '' && vorschlag !== k.form.bezeichnung
  const hint = abweichend ? `Von Hand und damit fest. Vorschlag: ${vorschlag}`
    : !bildetBezeichnung(k.vorlage) ? 'So steht der Artikel in Listen und Belegen'
      : vorschlag ? 'Entsteht aus den Angaben; überschreiben geht jederzeit' : 'Entsteht aus den Angaben, sobald sie vollständig sind'
  return (
    <>
      <Field id="mm-bezeichnung" label="Bezeichnung" required wide error={k.fehler.bezeichnung} hint={hint}>
        <input id="mm-bezeichnung" className="tw-input" value={eigene || geleert ? k.form.bezeichnung : vorschlag} maxLength={120} autoComplete="off" aria-required="true"
          onChange={(e) => { setGeleert(e.target.value === ''); k.setze('bezeichnung', e.target.value) }} onBlur={() => setGeleert(false)} {...fieldAria('mm-bezeichnung', k.fehler.bezeichnung, hint)} />
      </Field>
      {abweichend ? (
        <div className="tw-form-row tw-field-wide">
          <button type="button" className="tw-btn" onClick={() => k.setze('bezeichnung', '')}>Vorschlag übernehmen</button>
        </div>
      ) : null}
    </>
  )
}

export interface Indexwahl {
  indizes: readonly ArtikelIndex[]
  /** Schon freigegebener Index: es ist nichts zu tun. */
  frei: string | null
  darf: boolean
  gewaehlt: string
  onWahl: (index: string) => void
  fehler?: string
}

/** Vorartikel: welcher Zeichnungsindex mit dem Artikel freigegeben wird. */
function Indexfeld({ wahl }: { wahl: Indexwahl }) {
  const offene = wahl.indizes.filter((i) => i.status === 'InArbeit')
  if (wahl.frei !== null || !wahl.darf || offene.length === 0) {
    const text = wahl.frei ?? wahl.indizes.map((i) => `${i.index} (${INDEXSTATUS[i.status]})`).join(', ')
    return (
      <Field id="mm-index" label="Zeichnungsindex" error={wahl.fehler} hint={wahl.frei !== null ? 'freigegeben' : 'Freigeben darf ihn die Arbeitsvorbereitung'}>
        <input id="mm-index" className="tw-input tw-mono" readOnly value={text} {...fieldAria('mm-index', wahl.fehler, 'hint')} />
      </Field>
    )
  }
  return (
    <Field id="mm-index" label="Zeichnungsindex" required error={wahl.fehler} hint="Dieser Stand der Zeichnung wird mit dem Artikel freigegeben">
      <Auswahlliste id="mm-index" className="tw-auswahl-mono" value={wahl.gewaehlt} onChange={(e) => wahl.onWahl(e.target.value)} leer="keiner"
        eintraege={offene.map((i) => ({ wert: i.index, text: `${i.index} (${INDEXSTATUS[i.status]})` }))} {...fieldAria('mm-index', wahl.fehler, 'hint')} />
    </Field>
  )
}
