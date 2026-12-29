import type { ReactNode } from 'react'
import { gebinde, metergewicht, mitGebinde, mitMetergewicht } from '../../lib/artikelanlage'
import { suchePlatten } from '../../lib/auswahlsuche'
import { formatNumber } from '../../lib/format'
import {
  anzeigeEinheit,
  einheitenauswahl,
  feldregel,
  istRein,
  GLANZGRAD,
  KANTENAUSFUEHRUNG,
  OBERFLAECHE,
  UMRECHNUNG_UNLESBAR,
  werkstoffeZu,
  zahlText,
  zeigtFeld,
  type Artikel,
  type ArtikelFeldfehler,
  type ArtikelFormular,
  type ArtikelStamm,
  type Artikelvorlage,
  type Artikelvorlagen,
  type ArtikelVorschau,
  type Form,
  type Sorte,
  type Werkstoff,
} from '../../lib/material'
import { Auswahlliste } from '../Auswahlliste'
import { Field, fieldAria } from '../Field'
import { Kundenname } from '../partner/Kundenname'
import { Partnermarke } from '../partner/Partnermarke'

/** Alles, was ein Artikelfeld braucht; MM01 (geführt) und MM02 zeigen dieselben Felder. */
export interface Feldkontext {
  form: ArtikelFormular
  setForm: (f: (alt: ArtikelFormular) => ArtikelFormular) => void
  setze: (feld: keyof ArtikelFormular, wert: string) => void
  fehler: ArtikelFeldfehler
  stamm: ArtikelStamm | null
  vorlagen: Artikelvorlagen | null
  vorlage: Artikelvorlage | undefined
  werkstoffe: readonly Werkstoff[]
  /** Zuschnitt: Artikel zur eingetragenen Platte (`ausgangsartikel`), null, solange es keinen gibt. */
  platte: Artikel | null
  /** Gesicherter Artikel; null beim Anlegen. */
  artikel: Artikel | null
  vorschau: ArtikelVorschau | null
  darfIndexFreigeben: boolean
}

export type Feldname = 'form' | 'werkstoff' | 'sorte' | 'farbe' | 'masse' | 'ausgangsartikel' | 'endstaerke' | 'dickentoleranzMm' | 'kantenausfuehrung' | 'oberflaeche' | 'metergewicht' | 'dichteGcm3'
  | 'zeichnungsnummer' | 'zeichnungsindex' | 'kunde' | 'kundenSachnummer' | 'stueckgewichtKg' | 'gebinde' | 'hersteller' | 'herstellerTeilenummer'
  | 'basiseinheit' | 'lagereinheit' | 'einkaufseinheit' | 'verkaufseinheit' | 'chargenpflichtig'
  | 'zustand' | 'ausfuehrung' | 'beschichtung' | 'farbton' | 'glanzgrad' | 'norm'

const WERKSTOFFSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Art', gedaempft: true }, { kopf: 'Dichte', ende: true }]
const PLATTENSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Maße', gedaempft: true }]
const SORTENSPALTEN = [{ kopf: 'Sorte' }, { kopf: 'Einordnung' }, { kopf: 'Farben', gedaempft: true }]

/** Der eine Werkstoff zur Eingabe (Nummer oder Kurzname, „C45“ → 1.0503); undefined ohne oder mit mehreren Treffern. */
export function werkstoffVon(k: Pick<Feldkontext, 'form' | 'werkstoffe'>): Werkstoff | undefined {
  const treffer = werkstoffeZu(k.werkstoffe, k.form.werkstoff)
  return treffer.length === 1 ? treffer[0] : undefined
}
const vergleich = (s: string) => s.toLowerCase().replace(/[\s-]/g, '')
/** Stammsatz zur eingetragenen Sorte („schwarz bunt“ = „Schwarz-Bunt“). */
export const sorteVon = (w: Werkstoff | undefined, sorte: string): Sorte | undefined => (sorte.trim() ? w?.sorten.find((s) => vergleich(s.bezeichnung) === vergleich(sorte)) : undefined)
export const formVon = (k: Pick<Feldkontext, 'form' | 'stamm'>): Form | undefined => k.stamm?.formen.find((f) => f.form === k.form.form)

/** Wie der Server: Sorte und Farbe sind bei Rohstoff und Eigenhalbzeug erst mit einem Kunststoff Pflicht. */
const istPflicht = (k: Feldkontext, feld: string) =>
  feldregel(k.vorlage, feld) === 'Pflicht' && (!['sorte', 'farbe'].includes(feld) || werkstoffVon(k)?.art === 'Kunststoff')

/** Gebinde und Metergewicht sind je ein Feld: die Meldung zur Umrechnungszeile („beide Mengen“) passt dort nicht. */
const lesbar = (meldung: string | undefined, statt: string) => (meldung === UMRECHNUNG_UNLESBAR ? statt : meldung)

const KUNDENHINWEIS = 'Je Kunde und Zeichnung gibt es einen Artikel'

/** Ein Feld des Artikels; nichts, wenn es das Feld bei dieser Vorlage nicht gibt. */
export function Artikelfeld({ name, k }: { name: Feldname; k: Feldkontext }) {
  const { form, setze, fehler, stamm, vorlage } = k
  const zeigt = (feld: string) => zeigtFeld(vorlage, feld)
  const aendert = (feld: keyof ArtikelFormular) => (e: { target: { value: string } }) => setze(feld, e.target.value)
  /** Gewöhnliches Eingabefeld mit Beschriftung, Einheit und Meldung. */
  const eingabe = (feld: keyof ArtikelFormular, label: string, o: { hint?: string | null; unit?: string; zahl?: boolean; mono?: boolean; pflicht?: boolean; max?: number; kurz?: boolean; nurLesen?: boolean } = {}): ReactNode => (
    <Field id={`mm-${feld}`} label={label} unit={o.unit} number={o.zahl} short={o.kurz} required={o.pflicht} error={fehler[feld]} hint={o.hint}>
      <input id={`mm-${feld}`} className={`tw-input${o.zahl ? ' tw-input-end' : ''}${o.mono ? ' tw-mono' : ''}`} inputMode={o.zahl ? 'decimal' : undefined} autoComplete="off" maxLength={o.max} readOnly={o.nurLesen}
        aria-required={o.pflicht || undefined} value={form[feld] as string} onChange={aendert(feld)} {...fieldAria(`mm-${feld}`, fehler[feld], o.hint)} />
    </Field>
  )
  const mm = { unit: 'mm', zahl: true } as const
  /** Text für den Beleg; steht er auf der Zeichnung und das Feld ist leer, übernimmt ihn ein Klick. */
  const belegfeld = (feld: 'zustand' | 'ausfuehrung' | 'beschichtung' | 'farbton' | 'norm', label: string, max: number, hint: string): ReactNode => (zeigt(feld) && vorlage ? (
    <Field id={`mm-${feld}`} label={label} error={fehler[feld]} hint={hint} extra={lautZeichnung(feld)}>
      <input id={`mm-${feld}`} className="tw-input" autoComplete="off" maxLength={max} value={form[feld]} onChange={aendert(feld)} {...fieldAria(`mm-${feld}`, fehler[feld], hint)} />
    </Field>
  ) : null)
  const lautZeichnung = (feld: 'zustand' | 'ausfuehrung' | 'beschichtung' | 'farbton' | 'norm' | 'glanzgrad'): ReactNode => {
    const v = k.artikel?.lautZeichnung
    const wert = v && feld in v ? v[feld as keyof typeof v] : null
    return wert && !form[feld] ? <button type="button" className="tw-link tw-va-vorgabe" onClick={() => setze(feld, wert)}>Laut Zeichnung: {feld === 'glanzgrad' ? GLANZGRAD[wert] ?? wert : wert} übernehmen</button> : null
  }

  switch (name) {
    case 'form': {
      if (!zeigt('form') || (vorlage && vorlage.formen.length < 2)) return null
      // Die Formel hilft beim Prüfen in MM02; beim Anlegen steht der Rechenweg mit den eigenen Maßen rechts.
      const formel = k.artikel ? formVon(k)?.formel : undefined
      return (
        <Field id="mm-form" label="Form" required error={fehler.form} hint={formel}>
          <Auswahlliste id="mm-form" value={form.form} aria-required="true" onChange={aendert('form')} {...fieldAria('mm-form', fehler.form, formel)}
            eintraege={stamm?.formen.filter((x) => !vorlage || vorlage.formen.includes(x.form)).map((x) => ({ wert: x.form, text: x.bezeichnung })) ?? []} />
        </Field>
      )
    }
    case 'werkstoff': {
      if (!zeigt('werkstoff')) return null
      const treffer = werkstoffeZu(k.werkstoffe, form.werkstoff)
      const w = werkstoffVon(k)
      const laut = k.artikel?.werkstoffText ? `Laut Zeichnung: ${k.artikel.werkstoffText} · ` : ''
      const hint = laut + (w ? `${w.nummer === form.werkstoff.trim() ? '' : `${w.nummer} · `}${w.bezeichnung} · ${zahlText(w.dichteGcm3)} g/cm³${w.zerspanungsgruppe ? ` · Gruppe ${w.zerspanungsgruppe}` : ''}`
        : treffer.length > 1 ? `Mehrdeutig: ${treffer.slice(0, 5).map((x) => `${x.nummer} (${x.bezeichnung})`).join(', ')} – Nummer eintragen` : 'Nummer oder Kurzname, z. B. 1.0503 oder C45')
      return (
        <Field id="mm-werkstoff" label="Werkstoff" required={istPflicht(k, 'werkstoff') && k.artikel?.status !== 'Vorartikel'} error={fehler.werkstoff} hint={hint}>
          <Auswahlliste id="mm-werkstoff" className="tw-auswahl-mono" freitext value={form.werkstoff} maxLength={100} onChange={aendert('werkstoff')} keineTreffer="Kein Werkstoff gefunden." spalten={WERKSTOFFSPALTEN}
            eintraege={k.werkstoffe.filter((x) => !x.gesperrt).map((x) => ({ wert: x.nummer, text: x.nummer, zellen: [x.nummer, x.bezeichnung, x.art, `${zahlText(x.dichteGcm3)} g/cm³`], suche: x.kurzname ?? undefined }))} {...fieldAria('mm-werkstoff', fehler.werkstoff, hint)} />
        </Field>
      )
    }
    case 'sorte': {
      if (!zeigt('sorte')) return null
      const w = werkstoffVon(k)
      const s = sorteVon(w, form.sorte)
      const kunststoff = w?.art === 'Kunststoff'
      const hint = !kunststoff ? null
        : s ? (s.neuware ? 'Neuware laut Sortenstamm' : 'Regenerat laut Sortenstamm')
          : istRein(form.sorte) ? 'Neuware nach dem Namen; noch nicht im Sortenstamm'
          : form.sorte.trim() ? `Neu für ${w.kurzname ?? w.bezeichnung}: zählt als Regenerat. Neuware kennzeichnet man am Werkstoff (MW02).`
            : istPflicht(k, 'sorte') ? 'Bestimmt, ob der Artikel Neuware oder Regenerat ist' : 'Ohne Sorte gilt der Artikel als Neuware'
      const waehle = (e: { target: { value: string } }) => {
        const neu = sorteVon(w, e.target.value)
        setze('sorte', e.target.value)
        // Eine Sorte mit einer einzigen üblichen Farbe bringt sie mit.
        if (neu?.farben.length === 1 && !form.farbe.trim() && neu.farben[0]) setze('farbe', neu.farben[0])
        // Am gesicherten Artikel steht das Kennzeichen ausdrücklich da: es folgt der neuen Sorte.
        if (e.target.value.trim() && kunststoff && form.rezyklat && form.vorlage !== 'mahlgut') setze('rezyklat', (neu?.neuware ?? istRein(e.target.value)) ? 'Neuware' : 'Rezyklat')
      }
      return (
        <Field id="mm-sorte" label="Sorte" required={istPflicht(k, 'sorte')} error={fehler.sorte} hint={hint}>
          <Auswahlliste id="mm-sorte" freitext value={form.sorte} maxLength={40} aria-required={istPflicht(k, 'sorte') || undefined} onChange={waehle} spalten={SORTENSPALTEN}
            keineTreffer={w?.sorten.length ? 'Keine Sorte im Stamm heißt so.' : 'Zu diesem Werkstoff gibt es noch keine Sorten.'}
            eintraege={w?.sorten.filter((x) => !x.gesperrt).map((x) => ({ wert: x.bezeichnung, text: x.bezeichnung, zellen: [x.bezeichnung, x.neuware ? 'Neuware' : 'Regenerat', x.farben.join(', ')] })) ?? []} {...fieldAria('mm-sorte', fehler.sorte, hint)} />
        </Field>
      )
    }
    case 'farbe': {
      if (!zeigt('farbe')) return null
      const w = werkstoffVon(k)
      const farben = sorteVon(w, form.sorte)?.farben ?? [...new Set(w?.sorten.flatMap((s) => s.farben) ?? [])]
      return (
        <Field id="mm-farbe" label="Farbe" required={istPflicht(k, 'farbe')} error={fehler.farbe} hint="z. B. natur, schwarz, RAL 7016">
          <Auswahlliste id="mm-farbe" freitext value={form.farbe} maxLength={40} aria-required={istPflicht(k, 'farbe') || undefined} onChange={aendert('farbe')} keineTreffer="Neue Farbe."
            eintraege={farben.map((x) => ({ wert: x, text: x }))} {...fieldAria('mm-farbe', fehler.farbe, 'hint')} />
        </Field>
      )
    }
    case 'masse':
      if (!zeigt('form') && form.vorlage !== 'zuschnitt') return null
      return (
        <>
          {formVon(k)?.felder.filter((m) => form.vorlage !== 'zuschnitt' || m.feld !== 'mass1').map((m) => (
            <Field key={m.feld} id={`mm-${m.feld}`} label={form.vorlage === 'zuschnitt' ? (m.feld === 'laenge' ? 'Länge L' : 'Breite B') : m.bezeichnung} unit="mm" number required={m.pflicht || istPflicht(k, m.feld)} error={fehler[m.feld]}>
              <input id={`mm-${m.feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" aria-required={m.pflicht || istPflicht(k, m.feld) || undefined} value={form[m.feld]} onChange={aendert(m.feld)} {...fieldAria(`mm-${m.feld}`, fehler[m.feld])} />
            </Field>
          ))}
        </>
      )
    case 'ausgangsartikel': {
      if (!zeigt('ausgangsartikel') || form.vorlage !== 'zuschnitt') return null
      const platte = k.platte
      const hint = platte ? `${platte.bezeichnung} · Werkstoff, Sorte, Farbe und Dicke kommen von der Platte` : 'Werkstoff, Sorte, Farbe und Dicke kommen von der Platte'
      return (
        <Field id="mm-ausgangsartikel" label="Platte, aus der gesägt wird" required wide error={fehler.ausgangsartikel} hint={hint}>
          <Auswahlliste id="mm-ausgangsartikel" className="tw-auswahl-mono" freitext value={form.ausgangsartikel} maxLength={40} aria-required="true" onChange={aendert('ausgangsartikel')} keineTreffer="Keine Platte gefunden." spalten={PLATTENSPALTEN}
            placeholder="Nummer, Werkstoff oder Maß …" lade={suchePlatten} {...fieldAria('mm-ausgangsartikel', fehler.ausgangsartikel, hint)} />
        </Field>
      )
    }
    case 'endstaerke': {
      if (!zeigt('endstaerke') || form.vorlage !== 'zuschnitt') return null
      const dicke = k.platte?.mass1
      return eingabe('endstaerke', 'Endstärke', { ...mm, hint: `Leer = Dicke der Platte${dicke ? ` (${zahlText(dicke, 3)} mm)` : ''}; kleiner = beidseitig gehobelt` })
    }
    case 'dickentoleranzMm':
      return zeigt('dickentoleranzMm') && vorlage ? eingabe('dickentoleranzMm', 'Dickentoleranz ±', { ...mm, hint: 'Leer = keine Vorgabe' }) : null
    case 'kantenausfuehrung':
      if (!zeigt('kantenausfuehrung') || !vorlage) return null
      return (
        <Field id="mm-kantenausfuehrung" label="Kanten" error={fehler.kantenausfuehrung}>
          <Auswahlliste id="mm-kantenausfuehrung" value={form.kantenausfuehrung} onChange={aendert('kantenausfuehrung')} leer="keine Angabe" eintraege={(k.vorlagen?.kantenausfuehrungen ?? []).map((x) => ({ wert: x, text: KANTENAUSFUEHRUNG[x] ?? x }))} {...fieldAria('mm-kantenausfuehrung', fehler.kantenausfuehrung)} />
        </Field>
      )
    case 'oberflaeche':
      if (!zeigt('oberflaeche') || form.form !== 'Platte') return null
      return (
        <Field id="mm-oberflaeche" label="Oberfläche" error={fehler.oberflaeche} hint="Pressblank ist ein eigener Artikel mit eigenem Preis">
          <Auswahlliste id="mm-oberflaeche" value={form.oberflaeche || 'Gehobelt'} onChange={aendert('oberflaeche')} eintraege={(k.vorlagen?.oberflaechen ?? []).map((x) => ({ wert: x, text: OBERFLAECHE[x] ?? x }))} {...fieldAria('mm-oberflaeche', fehler.oberflaeche, 'hint')} />
        </Field>
      )
    case 'zustand': return belegfeld('zustand', 'Werkstoffzustand', 20, 'z. B. +QT, T6')
    case 'ausfuehrung': return belegfeld('ausfuehrung', 'Ausführung', 60, 'z. B. blank gezogen h9')
    case 'norm': return belegfeld('norm', 'Norm', 40, 'Maß- oder Produktnorm')
    case 'beschichtung': return belegfeld('beschichtung', 'Beschichtung', 60, 'z. B. verzinkt, brüniert; „ohne“, wenn keine')
    case 'farbton': return belegfeld('farbton', 'Farbton der Beschichtung', 30, 'z. B. RAL 7016')
    case 'glanzgrad':
      return zeigt('glanzgrad') && vorlage ? (
        <Field id="mm-glanzgrad" label="Glanzgrad" error={fehler.glanzgrad} extra={lautZeichnung('glanzgrad')}>
          <Auswahlliste id="mm-glanzgrad" value={form.glanzgrad} onChange={aendert('glanzgrad')} leer="keine Angabe" eintraege={(k.vorlagen?.glanzgrade ?? []).map((x) => ({ wert: x.wert, text: x.text }))} {...fieldAria('mm-glanzgrad', fehler.glanzgrad)} />
        </Field>
      ) : null
    case 'metergewicht': {
      if (form.form !== 'Profil' || form.basiseinheit !== 'KG') return null
      const zeile = form.einheiten.findIndex((b) => b.einheit === 'M')
      const meldung = fehler.einheiten ?? (zeile >= 0 ? lesbar(fehler[`einheiten[${zeile}]`], 'Metergewicht als Zahl eingeben, z. B. 0,42.') : undefined)
      const pflicht = form.vorlage === 'extrusionsprofil'
      return (
        <Field id="mm-metergewicht" label="Metergewicht" unit="kg/m" number required={pflicht} error={meldung} hint="Aus der Normtabelle oder gewogen">
          <input id="mm-metergewicht" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" aria-required={pflicht || undefined} value={metergewicht(form)} onChange={(e) => { const wert = e.target.value; k.setForm((f) => mitMetergewicht(f, wert)) }} {...fieldAria('mm-metergewicht', meldung, 'hint')} />
        </Field>
      )
    }
    case 'dichteGcm3': {
      const w = werkstoffVon(k)
      return zeigt('dichteGcm3') ? eingabe('dichteGcm3', 'Dichte am Artikel', { unit: 'g/cm³', zahl: true, hint: w ? `Leer = Werkstoff (${zahlText(w.dichteGcm3)} g/cm³)` : 'Leer = Dichte des Werkstoffs' }) : null
    }
    case 'zeichnungsnummer': {
      if (!zeigt('zeichnungsnummer')) return null
      const pflicht = feldregel(vorlage, 'zeichnungsnummer') === 'Pflicht'
      return (
        <>
          {pflicht ? null : (
            <label className="tw-check tw-field-wide">
              <input type="checkbox" checked={form.zeichnungsteil} onChange={(e) => { const angehakt = e.target.checked; k.setForm((x) => ({ ...x, zeichnungsteil: angehakt })) }} />
              Zeichnungsteil (Zeichnungsnummer und Index Pflicht)
            </label>
          )}
          {eingabe('zeichnungsnummer', 'Zeichnungsnummer', { mono: true, max: 40, pflicht: form.zeichnungsteil, hint: 'Vom Kunden oder eigene; nicht die Artikelnummer' })}
        </>
      )
    }
    case 'zeichnungsindex': {
      if (!zeigt('zeichnungsnummer')) return null
      if (k.artikel && k.artikel.indizes.length > 0) {
        return eingabe('zeichnungsindex', 'Aktueller Index', { mono: true, nurLesen: true, kurz: true, hint: k.artikel.zeichnungsindex ? 'Neue Indizes unten mit „Neuer Index“' : 'Noch keiner freigegeben, siehe Zeichnungsindizes' })
      }
      return eingabe('zeichnungsindex', 'Erster Index', {
        mono: true, max: 10, pflicht: form.zeichnungsteil, kurz: true,
        hint: k.darfIndexFreigeben ? 'Stand der Zeichnung, z. B. A; wird beim Sichern freigegeben' : 'Stand der Zeichnung, z. B. A; bleibt in Arbeit, bis ihn die Arbeitsvorbereitung freigibt',
      })
    }
    case 'kunde':
      return zeigt('kunde') ? (
        <Field id="mm-kunde" label="Kunde" error={fehler.kunde} hint={KUNDENHINWEIS} extra={<Partnermarke nummer={form.partner} text={form.kunde} artikel={k.artikel?.nummer} />}>
          <Kundenname id="mm-kunde" value={form.kunde} maxLength={80} onChange={(e, partner) => { setze('kunde', e.target.value); setze('partner', partner ?? '') }} {...fieldAria('mm-kunde', fehler.kunde, KUNDENHINWEIS)} />
        </Field>
      ) : null
    case 'kundenSachnummer':
      return zeigt('kundenSachnummer') ? eingabe('kundenSachnummer', 'Kunden-Sachnummer', { mono: true, max: 40, hint: 'Nummer des Teils beim Kunden' }) : null
    case 'stueckgewichtKg':
      return zeigt('stueckgewichtKg') && ['STK', 'KG'].includes(form.basiseinheit)
        ? eingabe('stueckgewichtKg', 'Stückgewicht', { unit: 'kg', zahl: true, pflicht: k.artikel?.status === 'Vorartikel', hint: `${k.artikel?.gewichtZeichnungKg ? `Laut Zeichnung: ${formatNumber(k.artikel.gewichtZeichnungKg, 3)} kg · ` : ''}Fertiggewicht; ergibt die Umrechnung Stk ↔ kg` }) : null
    case 'gebinde': {
      const g = gebinde(form, stamm)
      const meldung = g.index >= 0 ? lesbar(fehler[`einheiten[${g.index}]`], 'Inhalt als Zahl eingeben, z. B. 25.') : undefined
      const einheiten = stamm?.einheiten.eigene.filter((e) => !e.gesperrt || e.kennung === g.einheit) ?? []
      return (
        <>
          <Field id="mm-gebinde" label="Gebinde" hint="Sack, Karton, Gitterbox …; eigene in CUNI">
            <Auswahlliste id="mm-gebinde" value={g.einheit} onChange={(e) => { const wert = e.target.value; k.setForm((f) => mitGebinde(f, stamm, wert, g.inhalt)) }} leer="Ohne Gebinde" eintraege={einheiten.map((e) => ({ wert: e.kennung, text: e.bezeichnung }))} aria-describedby="mm-gebinde-msg" />
          </Field>
          {g.einheit ? (
            <Field id="mm-gebindeinhalt" label={`Inhalt je ${einheiten.find((e) => e.kennung === g.einheit)?.bezeichnung ?? g.einheit}`} unit={anzeigeEinheit(stamm, form.basiseinheit)} number required error={meldung}>
              <input id="mm-gebindeinhalt" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" aria-required="true" value={g.inhalt} onChange={(e) => { const wert = e.target.value; k.setForm((f) => mitGebinde(f, stamm, g.einheit, wert)) }} {...fieldAria('mm-gebindeinhalt', meldung)} />
            </Field>
          ) : null}
        </>
      )
    }
    case 'hersteller':
      return zeigt('hersteller') && vorlage ? eingabe('hersteller', 'Hersteller', { max: 80, hint: 'Wer es herstellt; gleiche Nummern verschiedener Hersteller sind verschiedene Artikel' }) : null
    case 'herstellerTeilenummer':
      return zeigt('herstellerTeilenummer') && vorlage ? eingabe('herstellerTeilenummer', 'Hersteller-Teilenummer', { mono: true, max: 40, hint: 'Nummer beim Hersteller oder Lieferanten' }) : null
    case 'basiseinheit':
    case 'lagereinheit':
    case 'einkaufseinheit':
    case 'verkaufseinheit': {
      if ((name === 'lagereinheit' && form.art === 'Dienstleistung') || (name === 'einkaufseinheit' && !zeigt('einkaufseinheit'))) return null
      const pflicht = name === 'basiseinheit' || name === 'lagereinheit'
      const label = { basiseinheit: 'Basiseinheit', lagereinheit: 'Lagereinheit', einkaufseinheit: 'Einkaufseinheit', verkaufseinheit: 'Verkaufseinheit' }[name]
      const hint = { basiseinheit: 'Darin rechnen Bestand, Preis und Kalkulation', lagereinheit: 'Darin zählt das Lager', einkaufseinheit: 'Darin wird bestellt', verkaufseinheit: 'Darin wird angeboten' }[name]
      return (
        <Field id={`mm-${name}`} label={label} required={pflicht} error={fehler[name]} hint={hint}>
          <Auswahlliste id={`mm-${name}`} value={form[name]} aria-required={pflicht || undefined} onChange={aendert(name)} filter leer={pflicht ? undefined : form.art === 'Dienstleistung' ? 'Wie Basiseinheit' : 'Wie Lagereinheit'} keineTreffer="Keine Einheit gefunden."
            eintraege={einheitenauswahl(stamm, [form.basiseinheit, form.lagereinheit, form.einkaufseinheit, form.verkaufseinheit, ...form.einheiten.map((b) => b.einheit)]).map((e) => ({ wert: e.kennung, text: e.text }))} {...fieldAria(`mm-${name}`, fehler[name], hint)} />
        </Field>
      )
    }
    case 'chargenpflichtig': {
      if (!zeigt('chargenpflichtig')) return null
      const hint = form.vorlage === 'zuschnitt' ? 'Vorschlag: wie die Platte' : 'Vorschlag: Rohstoff, Eigenhalbzeug und Kunststoff ja; Metall nur, wenn gefordert (Zeugnis 3.1)'
      return (
        <Field id="mm-chargenpflichtig" label="Chargenpflicht" error={fehler.chargenpflichtig} hint={hint}>
          <Auswahlliste id="mm-chargenpflichtig" value={form.chargenpflicht} onChange={aendert('chargenpflicht')} leer={k.vorschau && form.chargenpflicht === '' ? `Vorschlag: ${k.vorschau.chargenpflichtig ? 'Ja' : 'Nein'}` : 'Nach Vorschlag'}
            eintraege={[{ wert: 'ja', text: 'Ja' }, { wert: 'nein', text: 'Nein' }]} {...fieldAria('mm-chargenpflichtig', fehler.chargenpflichtig, 'hint')} />
        </Field>
      )
    }
  }
}

/** Setzt einen Wert und zieht nach, was daran hängt: Form → Basiseinheit, Basiseinheit → Lagereinheit, wenn sie ihr bisher gleich war. */
export function mitWert(f: ArtikelFormular, feld: keyof ArtikelFormular, wert: string, stamm: ArtikelStamm | null, vorlage: Artikelvorlage | undefined): ArtikelFormular {
  if (feld === 'form') {
    const basis = vorlage?.basiseinheit ?? stamm?.formen.find((x) => x.form === wert)?.basiseinheit ?? f.basiseinheit
    return { ...f, form: wert, basiseinheit: basis, lagereinheit: f.lagereinheit === f.basiseinheit ? basis : f.lagereinheit }
  }
  if (feld === 'basiseinheit') return { ...f, basiseinheit: wert, lagereinheit: f.lagereinheit === f.basiseinheit || f.art === 'Dienstleistung' ? wert : f.lagereinheit }
  return { ...f, [feld]: wert }
}
