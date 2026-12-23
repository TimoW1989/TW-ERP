// Geführte Artikelanlage (MM01, Freigabe eines Vorartikels aus MM05): Schritte, Zuordnung der Felder, Wechsel der Vorlage und
// die Angaben zum Lesen. Reine Funktionen; geprüft und gerechnet wird auf dem Server (…/artikel/vorschau).
import { parseNumber } from './format'
import {
  anzeigeEinheit,
  KANTENAUSFUEHRUNG,
  leeresArtikelformular,
  MASSFELDER,
  mengeText,
  mitVorlage,
  GLANZGRAD,
  OBERFLAECHE,
  werkstoffeZu,
  WERTFELDER,
  zeigtFeld,
  type Artikelart,
  type ArtikelFormular,
  type ArtikelStamm,
  type Artikelvorlage,
  type Artikelvorlagen,
  type ArtikelVorschau,
  type Werkstoff,
} from './material'

export type Schritt = 0 | 1 | 2 | 3
export const SCHRITTE = ['Artikelart', 'Werkstoff', 'Angaben', 'Zusammenfassung'] as const
export const LETZTER: Schritt = 3

/** Dienstleistung hat keinen Werkstoff, am Standardzuschnitt kommt er von der Platte: dann entfällt der Schritt. */
export const hatWerkstoffschritt = (v: Artikelvorlage | undefined): boolean => v === undefined || zeigtFeld(v, 'werkstoff')

/** Bildet das System die Bezeichnung? Bei Teilen, Baugruppen, Handelsware, Hilfsstoffen und Leistungen ist sie Handarbeit. */
export const bildetBezeichnung = (v: Artikelvorlage | undefined): boolean => v === undefined || !['Fertigteil', 'Baugruppe', 'Handelsware', 'Hilfsstoff', 'Dienstleistung'].includes(v.art)

export function naechster(s: Schritt, v: Artikelvorlage | undefined): Schritt {
  const n = Math.min(LETZTER, s + 1) as Schritt
  return n === 1 && !hatWerkstoffschritt(v) ? 2 : n
}
export function vorheriger(s: Schritt, v: Artikelvorlage | undefined): Schritt {
  const n = Math.max(0, s - 1) as Schritt
  return n === 1 && !hatWerkstoffschritt(v) ? 0 : n
}

/** Schritt, in dem ein Feld steht; unbekannte Felder gehören zu den Angaben. */
export function schrittZu(feld: string, v: Artikelvorlage | undefined): Schritt {
  if (feld === 'art' || feld === 'vorlage') return 0
  return ['werkstoff', 'sorte', 'farbe', 'rezyklat'].includes(feld) && hatWerkstoffschritt(v) ? 1 : 2
}

/** Fehler der Felder eines Schritts. */
export const fehlerIn = (fehler: Readonly<Partial<Record<string, string>>>, s: Schritt, v: Artikelvorlage | undefined): Record<string, string> =>
  Object.fromEntries(Object.entries(fehler).flatMap(([feld, text]) => (text !== undefined && schrittZu(feld, v) === s ? [[feld, text]] : [])))

/** Erster Schritt, dem etwas fehlt; null = alles Pflichtige ist da. */
export function ersterOffener(fehler: Readonly<Partial<Record<string, string>>>, v: Artikelvorlage | undefined): Schritt | null {
  const offen = Object.keys(fehler).filter((f) => fehler[f] !== undefined).map((f) => schrittZu(f, v))
  return offen.length ? (Math.min(...offen) as Schritt) : null
}

/**
 * Direkteinstieg über `#/artikel-anlegen/<wert>` bzw. `/nMM01 <wert>`: Kennung einer Vorlage („pressplatte“), Artikelart („Halbzeug“)
 * oder ihre Ziffer (1–9). Alles andere ist die Nummer eines Artikels, der als Vorlage dient (null).
 */
export function einstieg(liste: Artikelvorlagen, wert: string): { art: Artikelart; vorlage?: Artikelvorlage } | null {
  const w = wert.trim().toLowerCase()
  const vorlage = liste.vorlagen.find((v) => v.kennung === w)
  const art = liste.arten.find((a) => (vorlage ? a.art === vorlage.art : String(a.ziffer) === w || a.art.toLowerCase() === w))
  return art ? { art, vorlage } : null
}

/** Artikelart wählen: gibt es nur eine Vorlage, ist sie damit gewählt; sonst bleiben die Eingaben bis zur Wahl der Vorlage stehen. */
export const vorlagenZu = (liste: Artikelvorlagen | null, art: string): Artikelvorlage[] => liste?.vorlagen.filter((v) => v.art === art) ?? []

const NAMEN: Readonly<Record<string, string>> = {
  werkstoff: 'Werkstoff', sorte: 'Sorte', farbe: 'Farbe', laenge: 'Länge', breite: 'Breite', dichteGcm3: 'Dichte am Artikel', ausgangsartikel: 'Ausgangsplatte', endstaerke: 'Endstärke',
  zustand: 'Zustand', ausfuehrung: 'Ausführung', beschichtung: 'Beschichtung', farbton: 'Farbton', glanzgrad: 'Glanzgrad', norm: 'Norm',
  dickentoleranzMm: 'Dickentoleranz', hersteller: 'Hersteller', herstellerTeilenummer: 'Hersteller-Teilenummer', zeichnungsnummer: 'Zeichnungsnummer', kunde: 'Kunde', kundenSachnummer: 'Kunden-Sachnummer', stueckgewichtKg: 'Stückgewicht',
}

/**
 * Vorlage mitten in der Anlage wechseln: verworfen wird nur, was es bei der neuen nicht gibt oder dort etwas anderes hieße (Ø
 * einer Stange ist keine Plattendicke). `verworfen` nennt die Angaben in Worten.
 */
export function wechsleVorlage(f: ArtikelFormular, neu: Artikelvorlage, bisher: Artikelvorlage | undefined, stamm: ArtikelStamm | null, werkstoffe: readonly Werkstoff[]): { form: ArtikelFormular; verworfen: string[] } {
  // Zurück zur bisherigen Vorlage, bevor eine andere gewählt war: die Eingaben sind noch da.
  if (bisher?.kennung === neu.kennung) return { form: { ...f, art: neu.art, vorlage: neu.kennung }, verworfen: [] }
  const form = mitVorlage(f, neu)
  const verworfen: string[] = []
  const weg = (feld: keyof ArtikelFormular, name: string) => {
    if (typeof f[feld] === 'string' && f[feld].trim()) verworfen.push(name)
  }
  const massname = (kennung: string, feld: string) => stamm?.formen.find((x) => x.form === kennung)?.felder.find((m) => m.feld === feld)?.bezeichnung
  const laenge = (kennung: string) => `${massname(kennung, 'laenge') !== undefined}-${massname(kennung, 'breite') !== undefined}`
  for (const feld of MASSFELDER) {
    const alt = massname(f.form, feld)
    const passt = feld === 'laenge' || feld === 'breite' ? laenge(f.form) === laenge(form.form) && form[feld] !== '' : alt !== undefined && alt === massname(form.form, feld)
    if (passt) continue
    weg(feld, alt ?? NAMEN[feld] ?? 'Maß')
    form[feld] = ''
  }
  const werkstoff = werkstoffeZu(werkstoffe, f.werkstoff)
  if (neu.nurKunststoff && form.werkstoff && werkstoff.length === 1 && werkstoff[0]?.art !== 'Kunststoff') {
    Object.assign(form, { werkstoff: '', sorte: '', farbe: '' })
  }
  for (const feld of WERTFELDER) if (feld !== 'laenge' && feld !== 'breite' && form[feld] === '') weg(feld, NAMEN[feld] ?? feld)
  if (!form.zeichnungsindex) weg('zeichnungsindex', 'Index')
  // Umrechnungen von Hand gelten für ihre Basiseinheit; das Metergewicht nur für Profile.
  const bleibt = f.basiseinheit === form.basiseinheit ? f.einheiten.filter((b) => b.einheit !== 'M' || form.form === 'Profil') : []
  if (bleibt.length < f.einheiten.length) verworfen.push('Umrechnung von Hand')
  form.einheiten = bleibt
  // Von Hand gewählte Einheiten folgen der neuen Vorlage.
  if (bisher && (['basiseinheit', 'lagereinheit', 'einkaufseinheit', 'verkaufseinheit'] as const).some((e) => f[e] !== (bisher[e] ?? '') && f[e] !== form[e])) verworfen.push('eigene Einheiten')
  return { form, verworfen }
}

/** „Weiteren Artikel anlegen“: gleiche Art und Vorlage, sonst leer. */
export const leeresMitVorlage = (v: Artikelvorlage): ArtikelFormular => mitVorlage(leeresArtikelformular(), v)

// ---------- Gebinde und Metergewicht: Eingabefelder für je eine Umrechnung von Hand ----------

const istZaehleinheit = (stamm: ArtikelStamm | null, kennung: string) => stamm !== null && !stamm.einheiten.feste.some((e) => e.kennung === kennung)

/** Umrechnung des Gebindes (Sack, Karton …): die erste mit eigener Zähleinheit; `index` = Zeile im Formular für die Meldung. */
export function gebinde(f: ArtikelFormular, stamm: ArtikelStamm | null): { einheit: string; inhalt: string; index: number } {
  const index = f.einheiten.findIndex((b) => b.einheit !== '' && istZaehleinheit(stamm, b.einheit))
  const b = f.einheiten[index]
  return { einheit: b?.einheit ?? '', inhalt: b?.nenner ?? '', index }
}

/** Gebinde setzen; die Einkaufseinheit folgt, solange sie leer oder das bisherige Gebinde ist. */
export function mitGebinde(f: ArtikelFormular, stamm: ArtikelStamm | null, einheit: string, inhalt: string): ArtikelFormular {
  const alt = gebinde(f, stamm)
  const zeile = einheit ? [{ einheit, zaehler: '1', nenner: inhalt }] : []
  const einheiten = alt.index < 0 ? [...f.einheiten, ...zeile] : [...f.einheiten.slice(0, alt.index), ...zeile, ...f.einheiten.slice(alt.index + 1)]
  const folgt = f.einkaufseinheit === '' || f.einkaufseinheit === alt.einheit
  return { ...f, einheiten, einkaufseinheit: folgt ? einheit : f.einkaufseinheit, lagereinheit: alt.einheit && f.lagereinheit === alt.einheit ? einheit || f.basiseinheit : f.lagereinheit }
}

export const metergewicht = (f: ArtikelFormular): string => f.einheiten.find((b) => b.einheit === 'M')?.nenner ?? ''
export function mitMetergewicht(f: ArtikelFormular, text: string): ArtikelFormular {
  const rest = f.einheiten.filter((b) => b.einheit !== 'M')
  return { ...f, einheiten: text.trim() ? [...rest, { einheit: 'M', zaehler: '1', nenner: text }] : rest }
}

// ---------- Lesen ----------

/** Gewicht einer Lagereinheit in kg, sobald es sich aus den Angaben ergibt: „1 Stk (Lager)“ → 37,2. */
export function gewicht(v: ArtikelVorschau | null, lagereinheit: string, stamm: ArtikelStamm | null): { label: string; kg: number } | null {
  if (!v?.basiseinheit) return null
  const je = (einheit: string) => v.einheiten.find((e) => e.einheit === einheit)
  const basisJeLager = lagereinheit === v.basiseinheit ? 1 : je(lagereinheit)?.einsInBasis
  const kgJeBasis = v.basiseinheit === 'KG' ? 1 : je('KG')?.basisInEinheit
  if (!basisJeLager || !kgJeBasis || lagereinheit === 'KG') return null
  return { label: `1 ${anzeigeEinheit(stamm, lagereinheit)} (Lager)`, kg: basisJeLager * kgJeBasis }
}

/** Eine Zeile „Name: Wert“ der Vorschau und der Zusammenfassung. */
export interface Angabe { name: string; wert: string; mono?: boolean }

/** Ausgefüllte Angaben des dritten Schritts zum Lesen, in der Reihenfolge der Felder. */
export function angaben(f: ArtikelFormular, v: Artikelvorlage | undefined, stamm: ArtikelStamm | null): Angabe[] {
  const form = stamm?.formen.find((x) => x.form === f.form)
  const geb = gebinde(f, stamm)
  // Unlesbares steht so da, wie es eingetragen ist: „3 m“, nicht „3 m mm“.
  const mit = (wert: string, einheit: string, davor = '') => { const w = wert.trim(); return !w ? '' : Number.isFinite(parseNumber(w)) ? `${davor}${w} ${einheit}` : w }
  const zeilen: (Angabe | null)[] = [
    zeigtFeld(v, 'form') && (v?.formen.length ?? 0) > 1 && form ? { name: 'Form', wert: form.bezeichnung } : null,
    { name: 'Ausgangsplatte', wert: f.ausgangsartikel, mono: true },
    ...(form?.felder ?? []).map((m) => ({ name: m.bezeichnung, wert: mit(f[m.feld], 'mm') })),
    { name: 'Endstärke', wert: mit(f.endstaerke, 'mm') },
    { name: 'Dickentoleranz', wert: mit(f.dickentoleranzMm, 'mm', '± ') },
    { name: 'Kanten', wert: KANTENAUSFUEHRUNG[f.kantenausfuehrung] ?? '' },
    { name: 'Oberfläche', wert: OBERFLAECHE[f.oberflaeche] ?? '' },
    { name: 'Zustand', wert: f.zustand.trim() },
    { name: 'Ausführung', wert: f.ausfuehrung.trim() },
    { name: 'Norm', wert: f.norm.trim() },
    { name: 'Beschichtung', wert: [f.beschichtung.trim(), f.farbton.trim(), GLANZGRAD[f.glanzgrad]].filter(Boolean).join(', ') },
    { name: 'Metergewicht', wert: mit(metergewicht(f), 'kg/m') },
    { name: 'Dichte am Artikel', wert: mit(f.dichteGcm3, 'g/cm³') },
    { name: 'Zeichnungsnummer', wert: f.zeichnungsnummer.trim(), mono: true },
    { name: 'Index', wert: f.zeichnungsindex.trim(), mono: true },
    { name: 'Kunde', wert: f.kunde.trim() },
    { name: 'Kunden-Sachnummer', wert: f.kundenSachnummer.trim(), mono: true },
    { name: 'Stückgewicht', wert: mit(f.stueckgewichtKg, 'kg') },
    { name: 'Gebinde', wert: geb.einheit && `1 ${geb.einheit}${geb.inhalt ? ` = ${geb.inhalt} ${anzeigeEinheit(stamm, f.basiseinheit)}` : ''}` },
    { name: 'Hersteller', wert: f.hersteller.trim() },
    { name: 'Hersteller-Teilenummer', wert: f.herstellerTeilenummer.trim(), mono: true },
  ]
  return zeilen.filter((z): z is Angabe => z !== null && z.wert !== '')
}

/** Kurz für die Schrittleiste: Werkstoff und Sorte bzw. warum der Schritt entfällt. */
export function werkstoffKurz(f: ArtikelFormular, v: Artikelvorlage | undefined, werkstoff: Werkstoff | undefined): string {
  if (!hatWerkstoffschritt(v)) return f.vorlage === 'zuschnitt' ? 'von der Platte' : 'entfällt'
  if (!f.werkstoff.trim()) return ''
  return [werkstoff ? (werkstoff.kurzname && werkstoff.art === 'Kunststoff' ? werkstoff.kurzname : werkstoff.bezeichnung) : f.werkstoff.trim(), f.sorte.trim()].filter(Boolean).join(' · ')
}

/** Kurz für die Schrittleiste: Zeichnung mit Index, sonst die Maße. */
export function angabenKurz(f: ArtikelFormular, stamm: ArtikelStamm | null): string {
  if (f.zeichnungsnummer.trim()) return `${f.zeichnungsnummer.trim()}${f.zeichnungsindex.trim() ? ` · ${f.zeichnungsindex.trim()}` : ''}`
  const felder = stamm?.formen.find((x) => x.form === f.form)?.felder ?? []
  const masse = felder.map((m) => f[m.feld].trim()).filter(Boolean)
  return masse.length ? `${masse.join(' × ')} mm` : ''
}

/** Freie Nummern im Kreis: erst nennen, wenn es knapp wird. */
export const knapp = (frei: number | null, warnung: boolean): string => (warnung && frei !== null ? `nur noch ${mengeText(frei, 0)} Nummern frei` : '')
