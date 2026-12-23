import { useLayoutEffect, useRef, type ReactNode } from 'react'
import type { Mengenangabe } from '../../lib/api'
import { formatNumber } from '../../lib/format'
import { PREISEINHEITEN, weitereAngaben, type KalkulationsFormular } from '../../lib/kalkulationFormular'
import type { Teilauswahl } from '../../lib/kalkulationsteil'
import { Auswahlliste } from '../Auswahlliste'
import { Field, fieldAria } from '../Field'
import { Oberflaechenhilfe } from './Oberflaechenhilfe'
import { Teilangaben, Teilzeile } from './Teilzeile'

type Textfeld = 'bezeichnung' | 'losgroesse' | 'staffel' | 'mek' | 'materialHinweis' | 'fertiggewicht' | 'oberflaeche' | 'einstellteile' | 'ausschuss'
export type Kopffehler = Partial<Record<Textfeld | 'artikel' | 'index' | 'kunde', string>>

const WEITERE = ['fertiggewicht', 'oberflaeche', 'einstellteile', 'ausschuss'] as const
/** Im kompakten Kopf zugeklappt: Angaben, die aus der Anfrage kommen oder selten sind. */
const KOPF = ['artikel', 'index', 'kunde', 'bezeichnung', 'losgroesse', 'staffel', 'einstellteile', 'ausschuss'] as const

/**
 * Kopf einer Kalkulation: das Teil (Artikel, Index, Kunde), eine Zeile mit den täglichen Angaben, seltene unter „Weitere Angaben“. Deren Zusammenfassung nennt jeden
 * Wert, der vom Standard abweicht; ein Fehler darin klappt sie auf. Kennt weder Seite noch Server und passt sich der eigenen
 * Breite an (Container), damit später eine Positionsliste daneben Platz hat.
 */
export function Kalkulationskopf({ form, aendern, fehler, details, nurLesen, teilFest, kompakt = false, vorschlag, mengen, teil, onArtikel, kunde }: {
  form: KalkulationsFormular
  aendern: (teil: Partial<KalkulationsFormular>) => void
  fehler: Kopffehler
  /** Recht auf Kosten: Material je Stück und Rechenweg. */
  details: boolean
  nurLesen: boolean
  /** Teil aus der Anfrageposition: nicht änderbar, die Eingabe beginnt beim Material. */
  teilFest?: boolean
  /** Schnellkalkulation: Teil und Mengen stehen in der Anfrage; oben bleiben Material und die Stückwerte, der Rest klappt unter „Weitere Angaben“ auf. */
  kompakt?: boolean
  /** Empfohlene Preiseinheit bei kleinen Stückpreisen. */
  vorschlag: number | null
  mengen?: Mengenangabe
  /** Artikel aus dem Stamm zur eingegebenen Nummer. */
  teil: Teilauswahl | null
  onArtikel: (nummer: string) => void
  /** Partnernummer zum Kunden und was dabei zu beachten ist. */
  kunde?: ReactNode
}) {
  const weitere = useRef<HTMLDetailsElement>(null)
  const fehlerWeitere = [...(kompakt ? KOPF : WEITERE)].map((f) => fehler[f] ?? '').join('')
  // Vor dem Setzen des Fokus (mitFehlerfokus): ein Feld in einer zugeklappten Gruppe nimmt keinen an.
  useLayoutEffect(() => {
    if (fehlerWeitere && weitere.current) weitere.current.open = true
  }, [fehlerWeitere])

  const pauschal = form.material.length > 0
  const text = (feld: Textfeld) => ({ value: form[feld], autoComplete: 'off', onChange: (e: { target: { value: string } }) => aendern({ [feld]: e.target.value }) })
  const abweichend = weitereAngaben(form)

  const feld = {
    bezeichnung: (
      <Field id="ka-bezeichnung" label="Bezeichnung" required error={fehler.bezeichnung}>
        <input id="ka-bezeichnung" className="tw-input" maxLength={200} aria-required="true" title={form.bezeichnung || undefined} placeholder="Teil, z. B. Halter 5 mm S355" {...text('bezeichnung')} {...fieldAria('ka-bezeichnung', fehler.bezeichnung)} />
      </Field>
    ),
    losgroesse: (
      <Field id="losgroesse" label="Losgröße" unit="Stk" number required error={fehler.losgroesse}>
        <input id="losgroesse" className="tw-input tw-input-end" inputMode="numeric" data-gruppiert aria-required="true" {...text('losgroesse')} {...fieldAria('losgroesse', fehler.losgroesse)} />
      </Field>
    ),
    staffel: (
      <Field id="ka-staffel" label="Staffelmengen" unit="Stk" error={fehler.staffel}>
        <input id="ka-staffel" className="tw-input" placeholder="z. B. 50 200 500" title="Weitere Mengen, mit Leerzeichen getrennt; die Losgröße gehört immer dazu" {...text('staffel')} {...fieldAria('ka-staffel', fehler.staffel)} />
      </Field>
    ),
    preiseinheit: (
      <Field id="ka-preiseinheit" label="Preiseinheit" unit="Stk" number>
        <Auswahlliste id="ka-preiseinheit" className="tw-auswahl-ende" value={String(form.preiseinheit)} onChange={(e) => aendern({ preiseinheit: Number(e.target.value) })} eintraege={PREISEINHEITEN.map((n) => ({ wert: String(n), text: formatNumber(n, 0) }))} />
      </Field>
    ),
    mek: (
      <Field id="ka-mek" label="Material je Stück" unit="€" number hint={pauschal ? 'pauschal, zusätzlich' : undefined} error={fehler.mek}>
        <input id="ka-mek" data-startfeld={teilFest || undefined} className="tw-input tw-input-end" inputMode="decimal" title={`Materialeinzelkosten je Stück${form.mek ? `: ${form.mek} €` : ''}`} {...text('mek')} {...fieldAria('ka-mek', fehler.mek, pauschal ? 'hint' : undefined)} />
      </Field>
    ),
    material: (
      <Field id="ka-material" label="Material (Rechenweg)">
        <input id="ka-material" className="tw-input" maxLength={200} title={form.materialHinweis || undefined} placeholder="z. B. S355 5 mm, 0,82 kg" {...text('materialHinweis')} />
      </Field>
    ),
    fertiggewicht: (
      <Field id="ka-fertiggewicht" label="Fertiggewicht je Stück" unit="kg" number hint="für Fremdleistung je kg" error={fehler.fertiggewicht}>
        <input id="ka-fertiggewicht" className="tw-input tw-input-end" inputMode="decimal" {...text('fertiggewicht')} {...fieldAria('ka-fertiggewicht', fehler.fertiggewicht, 'hint')} />
      </Field>
    ),
    oberflaeche: (
      <Field id="ka-oberflaeche" label="Oberfläche je Stück" unit="m²" number hint="für Fremdleistung je m²" error={fehler.oberflaeche}>
        <input id="ka-oberflaeche" title="Umschalt+F8 führt hierher" className="tw-input tw-input-end" inputMode="decimal" {...text('oberflaeche')} {...fieldAria('ka-oberflaeche', fehler.oberflaeche, 'hint')} />
      </Field>
    ),
    einstellteile: (
      <Field id="ka-einstellteile" label="Einstellteile je Los" unit="Stk" number hint="zum Einfahren, nicht verkauft" error={fehler.einstellteile}>
        <input id="ka-einstellteile" className="tw-input tw-input-end" inputMode="numeric" data-gruppiert {...text('einstellteile')} {...fieldAria('ka-einstellteile', fehler.einstellteile, 'hint')} />
      </Field>
    ),
    ausschuss: (
      <Field id="ka-ausschuss" label="Ausschuss" unit="%" number hint="Mehrmenge, aufgerundet" error={fehler.ausschuss}>
        <input id="ka-ausschuss" className="tw-input tw-input-end" inputMode="decimal" {...text('ausschuss')} {...fieldAria('ka-ausschuss', fehler.ausschuss, 'hint')} />
      </Field>
    ),
  }
  const teilzeile = <Teilzeile form={form} teil={teil} fehler={fehler} nurLesen={nurLesen} fest={teilFest} ohneAngaben={kompakt} onArtikel={onArtikel} onTeil={(t) => aendern({ teil: { ...form.teil, ...t } })} />
  const oberflaechenhilfe = nurLesen ? null : <Oberflaechenhilfe onUebernehmen={(m2) => aendern({ oberflaeche: m2 })} />
  // Der Rechenweg nennt Preise: nur mit Recht auf die Kosten (der Server lässt ihn sonst weg).
  const material = details ? <>{feld.mek}{feld.material}</> : null

  return (
    <section className="tw-card tw-kopf" aria-label="Kopf">
      <div className="tw-card-body">
        {kompakt ? (
          <>
            {teil ? <Teilangaben teil={teil} index={form.teil.index} /> : null}
            {kunde}
            <div className={details ? 'tw-kopf-kompakt' : 'tw-kopf-kompakt tw-kopf-kompakt-kurz'}>{material}{feld.fertiggewicht}{feld.oberflaeche}</div>
          </>
        ) : (
          <>
            {teilzeile}
            {kunde}
            <div className={details ? 'tw-kopf-zeile' : 'tw-kopf-zeile tw-kopf-zeile-kurz'}>{feld.bezeichnung}{feld.losgroesse}{feld.staffel}{feld.preiseinheit}{material}</div>
          </>
        )}
        {vorschlag && !nurLesen ? (
          <p className="tw-caption tw-kopf-hinweis">
            {`Preis unter ${vorschlag === 100 ? '1 €' : '0,10 €'} je Stück: Preiseinheit ${formatNumber(vorschlag, 0)} empfohlen. `}
            <button type="button" className="tw-link" onClick={() => aendern({ preiseinheit: vorschlag })}>{`Preiseinheit ${formatNumber(vorschlag, 0)} übernehmen`}</button>
          </p>
        ) : null}
        <details ref={weitere} className="tw-mehr">
          <summary>
            Weitere Angaben{' '}
            {kompakt
              ? <span className="tw-mehr-werte">{[`Losgröße ${form.losgroesse.trim() || '–'} Stk`, form.staffel.trim() ? `Staffel ${form.staffel.trim()}` : null, form.preiseinheit > 1 ? `je ${formatNumber(form.preiseinheit, 0)} Stk` : null, ...weitereAngaben({ ...form, fertiggewicht: '', oberflaeche: '' })].filter(Boolean).join(' · ')}</span>
              : abweichend.length > 0
                ? <span className="tw-mehr-werte">{abweichend.join(' · ')}</span>
                : <span className="tw-caption">Fertiggewicht, Oberfläche, Einstellteile, Ausschuss · alle Standard</span>}
          </summary>
          {kompakt ? (
            <div className="tw-kopf-aufgeklappt">
              {teilzeile}
              <div className="tw-kopf-zeile tw-kopf-zeile-kurz">{feld.bezeichnung}{feld.losgroesse}{feld.staffel}{feld.preiseinheit}</div>
            </div>
          ) : null}
          <div className="tw-kopf-weitere">{kompakt ? null : <>{feld.fertiggewicht}{feld.oberflaeche}</>}{feld.einstellteile}{feld.ausschuss}</div>
          {oberflaechenhilfe}
        </details>
        {mengen && mengen.fertigungsmenge !== mengen.menge ? (
          <p className="tw-caption tw-kopf-hinweis">{`Gefertigt werden ${formatNumber(mengen.fertigungsmenge, 0)} Stk in ${formatNumber(mengen.lose, 0)} Los${mengen.lose === 1 ? '' : 'en'} für ${formatNumber(mengen.menge, 0)} Stk.`}</p>
        ) : null}
      </div>
    </section>
  )
}
