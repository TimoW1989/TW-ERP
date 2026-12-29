import { formatNumber } from '../../lib/format'
import { hrefFor } from '../../lib/router'
import type { KalkulationsFormular, TeilFormular } from '../../lib/kalkulationFormular'
import { getTeile, type Teilauswahl } from '../../lib/kalkulationsteil'
import { Auswahlliste, type Auswahltreffer } from '../Auswahlliste'
import { Field, fieldAria } from '../Field'
import { Kundenname } from '../partner/Kundenname'
import { istOhneZeichnung } from '../../lib/vorartikel'

const INDEXSTATUS: Readonly<Record<string, string>> = { InArbeit: 'in Arbeit', Freigegeben: 'freigegeben', Gesperrt: 'gesperrt' }
const SPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung' }, { kopf: 'Kunde', gedaempft: true }, { kopf: 'Status', gedaempft: true }]

/** Zeichnungsteile zum Text (Nummer, Bezeichnung, Zeichnung, Kunden-Sachnummer), auch Vorartikel. */
const sucheTeile = async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
  const l = (await getTeile(suche, signal)).filter((t) => t.zeichnungsteil || t.indizes.length > 0)
  return { eintraege: l.map((t) => ({ wert: t.nummer, text: t.nummer, zellen: [t.nummer, t.bezeichnung, t.zeichnungsnummer ?? '–', t.kunde ?? '–', t.status] })), treffer: l.length }
}

/** Was Artikel und Zeichnung zum Teil sagen: Index, Werkstoff, Oberfläche, Gewicht. */
export function Teilangaben({ teil, index }: { teil: Teilauswahl; index: string }) {
  return (
    <p className="tw-caption tw-kopf-hinweis">
      {[
        teil.zeichnungsnummer ? `Zeichnung ${teil.zeichnungsnummer}` : null,
        istOhneZeichnung(index) ? 'ohne Zeichnung' : index ? `Index ${index} ${INDEXSTATUS[teil.indizes.find((i) => i.index === index)?.status ?? ''] ?? ''}`.trim() : null,
        teil.status === 'Freigegeben' ? null : teil.status,
        teil.werkstoff ? `Werkstoff ${teil.werkstoffbezeichnung ?? teil.werkstoff}` : teil.lautZeichnung?.werkstoff ? `Werkstoff laut Zeichnung ${teil.lautZeichnung.werkstoff}, noch nicht zugeordnet` : 'Werkstoff noch offen',
        teil.lautZeichnung?.oberflaeche ? `Oberfläche ${teil.lautZeichnung.oberflaeche}` : null,
        teil.lautZeichnung?.gewichtKg ? `${formatNumber(teil.lautZeichnung.gewichtKg, 3)} kg laut Zeichnung` : null,
      ].filter(Boolean).join(' · ')}
      {' · '}
      <a className="tw-link" href={hrefFor({ page: 'artikel', nummer: teil.nummer, nurAnzeigen: true })} target="_blank" rel="noreferrer">Artikel öffnen</a>
    </p>
  )
}

/**
 * Erste Kopfzeile: welches Teil kalkuliert wird. Der Artikel bringt Index, Kunde, Zeichnung, Bezeichnung, Gewicht und Werkstoff mit; von
 * hier führt der Weg zur Zeichnung.
 */
export function Teilzeile({ form, teil, fehler, nurLesen, fest = false, ohneAngaben = false, onArtikel, onTeil }: {
  form: KalkulationsFormular
  /** Artikel aus dem Stamm; null, solange er nicht gefunden ist. */
  teil: Teilauswahl | null
  fehler: { artikel?: string; index?: string; kunde?: string }
  nurLesen: boolean
  /** Das Teil steht fest (Position einer Anfrage): nur ansehen. */
  fest?: boolean
  /** Die Angaben zum Teil stehen schon anderswo. */
  ohneAngaben?: boolean
  onArtikel: (nummer: string) => void
  onTeil: (teil: Partial<TeilFormular>) => void
}) {
  const t = form.teil
  const unbekannt = t.index.trim() && !teil?.indizes.some((i) => i.index === t.index)
  return (
    <>
      <div className="tw-kopf-teil">
        <Field id="ka-artikel" label="Artikel" required={!t.ohneArtikel} error={fehler.artikel}>
          <Auswahlliste id="ka-artikel" className="tw-auswahl-mono" freitext disabled={t.ohneArtikel || fest} value={t.artikel} maxLength={40} aria-required={!t.ohneArtikel} placeholder={t.ohneArtikel ? 'ohne' : 'Nummer oder Zeichnung'}
            onChange={(e) => onArtikel(e.target.value)} spalten={SPALTEN} lade={sucheTeile} keineTreffer="Kein Zeichnungsteil gefunden. Neue Teile in MM05 erfassen." {...fieldAria('ka-artikel', fehler.artikel)} />
        </Field>
        <Field id="ka-index" label="Index" required={!t.ohneArtikel} error={fehler.index}>
          <Auswahlliste id="ka-index" disabled={t.ohneArtikel || fest || !teil} value={t.index} aria-required={!t.ohneArtikel} onChange={(e) => onTeil({ index: e.target.value })}
            eintraege={[...(unbekannt ? [{ wert: t.index, text: t.index }] : []), ...(teil?.indizes ?? []).map((i) => ({ wert: i.index, text: i.status === 'Gesperrt' ? `${i.index} (gesperrt)` : i.index, gesperrt: i.status === 'Gesperrt' && i.index !== t.index }))]} {...fieldAria('ka-index', fehler.index)} />
        </Field>
        <Field id="ka-kunde" label="Kunde" error={fehler.kunde}>
          <Kundenname id="ka-kunde" disabled={fest} maxLength={100} value={t.kunde} title={t.kunde || undefined} onChange={(e, partner) => onTeil({ kunde: e.target.value, partner: partner ?? undefined })} {...fieldAria('ka-kunde', fehler.kunde)} />
        </Field>
        {fest ? null : <label className="tw-check tw-kopf-ohne">
          <input type="checkbox" checked={t.ohneArtikel} onChange={(e) => onTeil({ ohneArtikel: e.target.checked, ...(e.target.checked ? { artikel: '', index: '', zeichnungsnummer: '' } : {}) })} />
          Ohne Artikel
        </label>}
      </div>
      {teil ? (
        ohneAngaben ? null : <Teilangaben teil={teil} index={t.index} />
      ) : t.ohneArtikel && !nurLesen ? <p className="tw-caption tw-kopf-hinweis">Ohne Artikel lässt sich die Kalkulation sichern, aber nicht freigeben.</p> : null}
    </>
  )
}
