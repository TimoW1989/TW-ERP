// Materialpositionen der Kalkulation als Formular: Texte wie eingegeben, Übernahme aus Artikel oder Werkstoff, Umwandlung in den Auftrag.
// Gewicht, Aufrunden und Kosten rechnet immer der Server.
import type { Detailauftrag, Materialposition, Materialpreis, Materialpreisherkunft } from './api'
import { formatNumber, parseNumber, preiswert, zahlmeldung } from './format'
import type { Massfeld, Teilauswahl, Werkstoffauswahl, Zuschnittform } from './kalkulationsteil'
import type { Planuebernahme, Verschnittformular } from './verschnitt'
import { leeresFormular } from './verschnitt'

export interface MatZeile {
  key: number
  art: 'Zuschnitt' | 'Menge'
  /** Artikel- oder Werkstoffnummer, wie eingegeben. */
  material: string
  /** Womit die Zeile gefüllt ist; null, solange die Eingabe nichts Bekanntes nennt. */
  quelle: 'artikel' | 'werkstoff' | null
  bezeichnung: string
  werkstoff: string
  form: string
  masse: Readonly<Record<Massfeld, string>>
  endstaerke: string
  dichte: string
  teile: string
  menge: string
  verschnitt: string
  einheit: string
  preis: string
  herkunft: Materialpreisherkunft
  /** Stand des Preises (ISO-Datum) oder leer. */
  stand: string
  nachweis: string
  stichtag: string
  /** Neu gewähltes Material: Der Preis folgt dem Stamm, bei `einheit` auch in dessen Einheit. Gesicherte Positionen folgen nie von selbst. */
  folgt: 'einheit' | 'preis' | null
  beigestellt: boolean
  /** Gewicht je Zuschnitt von Hand, nur ohne Form. */
  kg: string
  /** Rohmaß, Teile je Zuschnitt und Verschnitt stammen aus diesem Verschnittplan; leer = von Hand. */
  plan: string
  /** Teile je Los, für die der Plan galt. */
  planmenge: number | null
}

let naechsterKey = 1
const key = () => naechsterKey++
const feld = (n: number | null | undefined) => (n == null ? '' : formatNumber(n, 10).replace(/,?0+$/, ''))
const LEERE_MASSE: Readonly<Record<Massfeld, string>> = { mass1: '', mass2: '', mass3: '', laenge: '', breite: '' }

/** Übliche Preiseinheiten; am Zuschnitt gilt „Stk“ je Zuschnitt. */
export const ZUSCHNITTEINHEITEN = [{ wert: 'KG', text: '€/kg' }, { wert: 'STK', text: '€/Zuschnitt' }, { wert: 'M', text: '€/m' }, { wert: 'M2', text: '€/m²' }] as const
export const MENGENEINHEITEN = [{ wert: 'STK', text: '€/Stk' }, { wert: 'KG', text: '€/kg' }, { wert: 'M', text: '€/m' }, { wert: 'M2', text: '€/m²' }, { wert: 'L', text: '€/l' }] as const
export const EINHEIT_TEXT: Readonly<Record<string, string>> = { KG: 'kg', STK: 'Stk', M: 'm', M2: 'm²', L: 'l' }

export function leereMatZeile(): MatZeile {
  return { key: key(), art: 'Zuschnitt', material: '', quelle: null, bezeichnung: '', werkstoff: '', form: 'Platte', masse: LEERE_MASSE, endstaerke: '', dichte: '', teile: '1', menge: '1', verschnitt: '0', einheit: 'KG', preis: '', herkunft: 'Manuell', stand: '', nachweis: '', stichtag: '', folgt: null, beigestellt: false, kg: '', plan: '', planmenge: null }
}

export const matZeile = (p: Materialposition): MatZeile => ({
  key: key(),
  art: p.art,
  material: p.artikel ?? p.werkstoff ?? '',
  quelle: p.artikel ? 'artikel' : p.werkstoff ? 'werkstoff' : null,
  bezeichnung: p.bezeichnung,
  werkstoff: p.werkstoff ?? '',
  form: p.form ?? '',
  masse: { mass1: feld(p.mass1), mass2: feld(p.mass2), mass3: feld(p.mass3), laenge: feld(p.laenge), breite: feld(p.breite) },
  endstaerke: feld(p.endstaerke),
  dichte: feld(p.dichteGcm3),
  teile: String(p.teileJeZuschnitt),
  menge: feld(p.mengeJeTeil),
  verschnitt: feld(p.verschnittProzent) || '0',
  einheit: p.einheit,
  preis: preiswert(p.preisEuro),
  herkunft: p.preisherkunft,
  stand: p.preisstand ?? '',
  nachweis: p.preisnachweis ?? '',
  stichtag: p.preisstichtag ?? '',
  folgt: null,
  beigestellt: p.beigestellt,
  kg: feld(p.kgJeZuschnitt),
  plan: p.verschnittnachweis ?? '',
  planmenge: p.verschnittmenge ?? null,
})

/** Artikel, aus dem man zuschneidet (Platte, Stange …); alles andere geht als feste Menge je Teil ein. */
const zuschneidbar = (t: Pick<Teilauswahl, 'form'>, formen: readonly Zuschnittform[]) => formen.some((f) => f.form === t.form)

const OHNE_PREIS = { preis: '', stand: '', nachweis: '', stichtag: '' }
/** Den Preis aus dem Stamm holen lassen, solange keiner von Hand dasteht. */
const holePreis = (z: MatZeile, folgt: 'einheit' | 'preis'): MatZeile => (z.preis.trim() && z.herkunft === 'Manuell' ? z : { ...z, ...OHNE_PREIS, herkunft: 'Materialpreis', folgt })

/** Einsatzmaterial aus dem Artikel: Form, Querschnitt bzw. Dicke, Dichte und Materialpreis; das Zuschnittmaß bleibt, wie eingegeben. */
export function ausArtikel(z: MatZeile, t: Teilauswahl, formen: readonly Zuschnittform[]): MatZeile {
  const zuschnitt = zuschneidbar(t, formen)
  const neu: MatZeile = {
    ...z,
    material: t.nummer,
    quelle: 'artikel',
    bezeichnung: t.bezeichnung,
    werkstoff: t.werkstoff ?? '',
    art: zuschnitt ? 'Zuschnitt' : 'Menge',
    form: zuschnitt ? t.form : '',
    masse: zuschnitt ? { ...z.masse, mass1: feld(t.masse?.mass1), mass2: feld(t.masse?.mass2), mass3: feld(t.masse?.mass3) } : LEERE_MASSE,
    dichte: feld(t.dichteGcm3 || null),
    einheit: zuschnitt ? 'KG' : MENGENEINHEITEN.some((e) => e.wert === t.lagereinheit) ? t.lagereinheit : 'STK',
    endstaerke: zuschnitt ? z.endstaerke : '',
  }
  return holePreis(neu, 'einheit')
}

/** Nur der Werkstoff ist bekannt: Form und alle Maße gibt der Kalkulator ein. */
export function ausWerkstoff(z: MatZeile, w: Werkstoffauswahl): MatZeile {
  return holePreis({ ...z, material: w.nummer, quelle: 'werkstoff', werkstoff: w.nummer, bezeichnung: w.bezeichnung, art: 'Zuschnitt', form: z.form || 'Platte', dichte: feld(w.dichteGcm3) }, 'einheit')
}

/** Preis von Hand: Herkunft und Stand fallen weg (den Tag setzt der Server beim Sichern). */
export const setzePreis = (z: MatZeile, preis: string): MatZeile => ({ ...z, ...OHNE_PREIS, preis, herkunft: 'Manuell', folgt: null })
/** Andere Einheit: Ein Preis von Hand bleibt stehen, einer aus dem Stamm wird umgerechnet neu geholt. */
export const setzeEinheit = (z: MatZeile, einheit: string): MatZeile => holePreis(z.herkunft === 'Manuell' ? { ...setzePreis(z, z.preis), einheit } : { ...z, einheit }, 'preis')
export const uebernimmPreis = (z: MatZeile, p: Materialpreis): MatZeile =>
  p.preisEuro == null ? z : { ...z, preis: preiswert(p.preisEuro), einheit: p.einheit, herkunft: p.preisherkunft, stand: p.preisstand ?? '', nachweis: p.preisnachweis ?? '', stichtag: p.preisstichtag }

/** Antwort des Stamms in eine Zeile, die ihm folgt. Ohne Modul Preise (null) kommt der Preis von Hand; ohne gültigen Preis bleibt das Feld leer und die Karte meldet es. */
export function folgePreis(z: MatZeile, p: Materialpreis | null): MatZeile {
  if (z.folgt === null) return z
  if (p === null) return { ...z, ...OHNE_PREIS, herkunft: 'Manuell', folgt: null }
  return p.preisEuro == null ? { ...z, ...OHNE_PREIS } : { ...uebernimmPreis(z, p), folgt: 'preis' }
}
/** Fragt die Zeile nach einem Preis? */
export const brauchtPreis = (z: MatZeile): boolean => z.quelle !== null && !z.beigestellt && (z.herkunft !== 'Manuell' || !z.preis.trim())
/** Weicht der gesicherte Preis vom heutigen ab? */
export const preisWeichtAb = (z: MatZeile, p: Materialpreis | null | undefined): p is Materialpreis & { preisEuro: number } =>
  z.herkunft !== 'Manuell' && z.folgt === null && !z.beigestellt && p?.preisEuro != null && (p.preisEuro !== parseNumber(z.preis || '0') || p.einheit !== z.einheit)

export const istFlach = (z: Pick<MatZeile, 'form'>) => z.form === 'Platte' || z.form === 'Blech'

/** „500 × 300 × 25 mm“ bzw. „Ø 20 × 33 mm“ für Zeile und Knöpfe. */
export function massText(z: MatZeile): string {
  const m = z.masse
  const teile = istFlach(z) ? [m.laenge, m.breite, m.mass1] : [`${z.form === 'StangeRund' || z.form === 'Rohr' ? 'Ø ' : ''}${m.mass1}`, m.mass2, m.mass3, m.laenge]
  return `${teile.filter((t) => t.trim()).join(' × ')} mm`
}

/** Formular → Materialposition; Fehlerschlüssel „mat-<key>-<feld>“. */
export function matZuAuftrag(z: MatZeile, nummer: number, formen: readonly Zuschnittform[], fehler: Record<string, string>): Materialposition {
  const wer = `Material ${nummer}`
  const zahl = (name: string, text: string, titel: string, pflicht = false): number | null => {
    if (!text.trim()) {
      if (pflicht) fehler[`mat-${z.key}-${name}`] = `${wer}: ${titel} fehlt.`
      return null
    }
    const n = parseNumber(text)
    if (Number.isNaN(n)) { fehler[`mat-${z.key}-${name}`] = `${wer}: ${zahlmeldung(text, `${titel} ist keine Zahl.`)}`; return null }
    return n
  }
  if (!z.bezeichnung.trim() && !z.material.trim()) fehler[`mat-${z.key}-material`] = `${wer}: Artikel oder Werkstoff fehlt.`
  const zuschnitt = z.art === 'Zuschnitt'
  const felder = zuschnitt ? (formen.find((f) => f.form === z.form)?.masse ?? []) : []
  const mass = (f: Massfeld) => {
    // Formen noch nicht geladen (oder ohne Modul Material): nichts verlieren, der Server prüft.
    if (zuschnitt && formen.length === 0) return zahl(f, z.masse[f], 'Maß')
    const m = felder.find((x) => x.feld === f)
    return m ? zahl(f, z.masse[f], m.bezeichnung, z.einheit === 'KG' && !m.bezeichnung.includes('leer =')) : null
  }
  const teile = zuschnitt ? (zahl('teile', z.teile, 'Teile je Zuschnitt', true) ?? 1) : 1
  if (zuschnitt && !fehler[`mat-${z.key}-teile`] && !(Number.isInteger(teile) && teile >= 1)) fehler[`mat-${z.key}-teile`] = `${wer}: Teile je Zuschnitt muss eine ganze Zahl ab 1 sein.`
  return {
    bezeichnung: z.bezeichnung.trim() || z.material.trim(),
    art: z.art,
    artikel: z.quelle === 'artikel' ? z.material.trim() : null,
    werkstoff: z.werkstoff.trim() || null,
    form: zuschnitt ? z.form || null : null,
    mass1: mass('mass1'),
    mass2: mass('mass2'),
    mass3: mass('mass3'),
    laenge: mass('laenge'),
    breite: mass('breite'),
    endstaerke: zuschnitt && istFlach(z) ? zahl('endstaerke', z.endstaerke, 'Endstärke') : null,
    dichteGcm3: zahl('dichte', z.dichte, 'Dichte'),
    teileJeZuschnitt: teile,
    mengeJeTeil: zuschnitt ? 1 : (zahl('menge', z.menge, 'Menge je Teil', true) ?? 1),
    verschnittProzent: zahl('verschnitt', z.verschnitt, 'Verschnitt') ?? 0,
    einheit: z.einheit,
    // Folgt der Preis dem Stamm, setzt ihn der Server ein oder sagt, warum es keinen gibt.
    preisEuro: z.beigestellt ? null : zahl('preis', z.preis, 'Preis', z.folgt === null),
    preisherkunft: z.herkunft,
    preisstand: z.stand || null,
    preisnachweis: z.nachweis || null,
    preisstichtag: z.stichtag || null,
    beigestellt: z.beigestellt,
    kgJeZuschnitt: zuschnitt && !z.form ? zahl('kg', z.kg, 'Gewicht je Zuschnitt', z.einheit === 'KG') : null,
    verschnittnachweis: z.plan || null,
    verschnittmenge: z.plan ? z.planmenge : null,
  }
}

// ---------- Detailkalkulation ----------

export interface Detailvorgabe { werte: Readonly<Record<string, string>>; auswahl: Readonly<Record<string, string>> }

/**
 * Was die Detailkalkulation nicht noch einmal fragen muss: Werkstoffgruppe aus dem Artikel bzw. Einsatzmaterial, Rohteil und Teile je
 * Zuschnitt aus dem ersten Zuschnitt (gehobelt: Endstärke), Ausgangs-Ø aus der Rundstange.
 */
export function detailvorgabe(material: readonly MatZeile[], gruppe: string | null): Detailvorgabe {
  const z = material.find((m) => m.art === 'Zuschnitt')
  const werte: Record<string, string> = {}
  const setze = (name: string, text: string) => { if (text.trim()) werte[name] = text.trim() }
  if (z && istFlach(z)) {
    setze('rohteilLMm', z.masse.laenge)
    setze('rohteilBMm', z.masse.breite)
    setze('rohteilHMm', z.endstaerke || z.masse.mass1)
    if (z.teile.trim() !== '1') setze('teileJeZuschnitt', z.teile)
  } else if (z?.form === 'StangeRund') setze('ausgangsdurchmesserMm', z.masse.mass1)
  return { werte, auswahl: gruppe ? { werkstoffgruppe: gruppe } : {} }
}

export interface Rohteilvorschlag { ag: string; laenge: string; breite: string; dicke: string; durchmesser: string; teile: string; text: string }

/** Mengenergebnis der Detailkalkulation als Vorschlag für das Material: Rohteil und Teile je Zuschnitt bzw. Ausgangs-Ø aus dem ersten Detail, das sie nennt. */
export function rohteilAusDetail(arbeitsgaenge: readonly { nummer: string; detail: Detailauftrag | null }[]): Rohteilvorschlag | null {
  for (const ag of arbeitsgaenge) {
    const w = (name: string) => feld(ag.detail?.kopf.werte[name])
    const [l, b, h, d, teile] = [w('rohteilLMm'), w('rohteilBMm'), w('rohteilHMm'), w('ausgangsdurchmesserMm'), w('teileJeZuschnitt') || '1']
    if (l && b && h) return { ag: ag.nummer, laenge: l, breite: b, dicke: h, durchmesser: '', teile, text: `${l} × ${b} × ${h} mm${teile === '1' ? '' : `, ${teile} Teile je Zuschnitt`}` }
    if (d) return { ag: ag.nummer, laenge: '', breite: '', dicke: '', durchmesser: d, teile: '1', text: `Rundstange Ø ${d} mm` }
  }
  return null
}

/** Weicht das Rohteil im Detail vom Material ab? Gehobelt zählt die Endstärke. Leere Angaben im Material zählen nicht als gleich. */
export function rohteilWeichtAb(r: Rohteilvorschlag, material: readonly MatZeile[]): boolean {
  const z = material.find((m) => m.art === 'Zuschnitt')
  if (!z) return true
  const gleich = (a: string, b: string) => parseNumber(a || '0') === parseNumber(b || '0')
  return r.durchmesser ? !(z.form === 'StangeRund' && gleich(r.durchmesser, z.masse.mass1))
    : !(istFlach(z) && gleich(r.laenge, z.masse.laenge) && gleich(r.breite, z.masse.breite) && gleich(r.dicke, z.endstaerke || z.masse.mass1) && gleich(r.teile, z.teile))
}

/** Vorschlag in den ersten Zuschnitt übernehmen (oder einen neuen anlegen). Eine dickere Platte bleibt Ausgangsdicke, das Rohteil ist dann die Endstärke. */
export function uebernimmRohteil(material: readonly MatZeile[], r: Rohteilvorschlag): MatZeile[] {
  const i = material.findIndex((m) => m.art === 'Zuschnitt')
  const z = material[i] ?? leereMatZeile()
  const dicke = parseNumber(z.masse.mass1 || '0')
  const ausArtikelDicke = z.quelle === 'artikel' && istFlach(z) && dicke >= parseNumber(r.dicke || '0') && dicke > 0
  const neu: MatZeile = r.durchmesser
    ? { ...z, form: 'StangeRund', masse: { ...z.masse, mass1: r.durchmesser, breite: '' } }
    : {
        ...z,
        form: istFlach(z) ? z.form : 'Platte',
        masse: { ...LEERE_MASSE, mass1: ausArtikelDicke ? z.masse.mass1 : r.dicke, laenge: r.laenge, breite: r.breite },
        endstaerke: ausArtikelDicke && dicke > parseNumber(r.dicke) ? r.dicke : '',
        teile: r.teile,
      }
  return i < 0 ? [...material, neu] : material.map((m, j) => (j === i ? neu : m))
}

// ---------- Verschnittplan (KA31) ----------

/**
 * Wird etwas geändert, wofür der Plan gerechnet hat, gilt sein Nachweis nicht mehr; die Werte bleiben als Eingabe von Hand. Kommt
 * ein Preis je Zuschnitt, steckt der Verschnitt schon darin: Der Satz aus dem Plan wird 0, damit er nicht doppelt zählt.
 */
export function ohneAltenPlan(vorher: readonly MatZeile[], nachher: MatZeile[]): MatZeile[] {
  const stand = (z: MatZeile) => [z.art, z.material, z.form, z.masse.laenge, z.masse.breite, z.masse.mass1, z.endstaerke, z.teile, z.verschnitt].join('|')
  return nachher.map((z) => {
    const alt = z.plan ? vorher.find((x) => x.key === z.key) : undefined
    if (!alt || alt.plan !== z.plan) return z
    if (stand(alt) !== stand(z) || (alt.einheit === 'STK' && z.einheit !== 'STK')) return { ...z, plan: '', planmenge: null }
    return alt.einheit !== 'STK' && z.einheit === 'STK' ? { ...z, verschnitt: '0' } : z
  })
}

export interface Fertigmasse { laenge: string; breite: string; dicke: string }
/**
 * Fertigmaße eines flachen Teils: aus dem Artikel, sonst aus der Bezeichnung („Platte 505 × 305 × 20“, das kleinste von drei Maßen ist die Dicke). Mit Ø ist es kein
 * flaches Teil, dann bleiben die Felder leer.
 */
export function fertigmasse(teil: Pick<Teilauswahl, 'masse'> | null, bezeichnung: string): Fertigmasse | null {
  const m = teil?.masse
  if (m?.laenge && m.breite) return { laenge: feld(m.laenge), breite: feld(m.breite), dicke: feld(m.mass1) }
  if (/[Øø⌀]/.test(bezeichnung)) return null
  const treffer = /(?<![\w.,])\d+(?:[.,]\d+)*(?:\s*[×xX]\s*\d+(?:[.,]\d+)*){1,2}/.exec(bezeichnung)?.[0]
  const zahlen = (treffer?.split(/[×xX]/) ?? []).map((t) => parseNumber(t.trim())).filter((n) => n > 0).sort((a, b) => b - a)
  const [l, b, d] = zahlen
  return l && b ? { laenge: feld(l), breite: feld(b), dicke: feld(d) } : null
}

/** „Rohmaß finden“: Fertigteil mit allem, was die Kalkulation schon weiß. Ein Rohmaß in der Zeile ist kein Fertigmaß und wird nicht vorgeschlagen. */
export function planformular(z: MatZeile | null, werkstoff: string, masse: Fertigmasse | null, menge: number | null, lager: Pick<Teilauswahl, 'sorte' | 'farbe'> | null): Verschnittformular {
  const leer = leeresFormular()
  const endstaerke = z?.endstaerke.trim() ?? ''
  const platte = z?.masse.mass1.trim() ?? ''
  const teile = z?.teile.trim() ?? ''
  return {
    ...leer, nutzung: 'Fertigteil', werkstoff, sorte: lager?.sorte ?? '', farbe: lager?.farbe ?? '',
    dicke: endstaerke || masse?.dicke || platte,
    // Steht nur eine Plattendicke da, wird die Platte in voller Dicke verwendet.
    hobeln: Boolean(endstaerke || masse?.dicke) || !platte,
    plattendicke: endstaerke ? platte : '',
    zeilen: leer.zeilen.map((x) => ({ ...x, laenge: masse?.laenge ?? '', breite: masse?.breite ?? '', menge: menge ? feld(menge) : '', teile: teile === '1' ? '' : teile })),
  }
}

/** Die eine Lagerplatte, aus der geschnitten wird: die schon gewählte, sonst die einzige im Format. Pressblanke Platten werden nicht gehobelt. */
export function plattenartikel(z: MatZeile | null, u: Planuebernahme): string | null {
  const moeglich = u.artikel.filter((a) => u.endstaerkeMm === null || a.oberflaeche !== 'Pressblank').map((a) => a.artikel)
  return z?.quelle === 'artikel' && moeglich.includes(z.material.trim()) ? z.material.trim() : moeglich.length === 1 ? (moeglich[0] ?? null) : null
}

/**
 * Plan in die Materialzeile (oder eine neue): Rohmaß, Plattendicke, Endstärke, Teile je Zuschnitt und Verschnitt. Der Satz aus dem Plan ersetzt den von Hand, er kommt
 * nie dazu. Bei einem Preis je Zuschnitt ist der Verschnitt schon im Preis: 0. Ein Preis von Hand bleibt stehen.
 */
export function uebernimmPlan(material: readonly MatZeile[], key: number | null, u: Planuebernahme, stamm: { artikel: Teilauswahl | null; werkstoff: Werkstoffauswahl | null; formen: readonly Zuschnittform[] }): MatZeile[] {
  const alt = material.find((m) => m.key === key)
  const basis = alt ?? leereMatZeile()
  const vonHand = basis.preis.trim() !== '' && basis.herkunft === 'Manuell'
  const gleich = basis.quelle === 'artikel' ? stamm.artikel?.nummer === basis.material.trim() : basis.quelle === 'werkstoff' && !stamm.artikel && basis.werkstoff === (u.werkstoff ?? basis.werkstoff)
  const { einheit } = basis
  const stoff = gleich ? basis : stamm.artikel ? ausArtikel(basis, stamm.artikel, stamm.formen) : stamm.werkstoff ? ausWerkstoff(basis, stamm.werkstoff) : basis
  const neu: MatZeile = {
    ...stoff,
    ...(vonHand ? { einheit } : {}),
    art: 'Zuschnitt',
    form: istFlach(stoff) ? stoff.form : 'Platte',
    masse: { ...LEERE_MASSE, mass1: feld(u.plattendickeMm), laenge: feld(u.laengeMm), breite: feld(u.breiteMm) },
    endstaerke: feld(u.endstaerkeMm),
    teile: String(u.teileJeZuschnitt),
    verschnitt: vonHand && einheit === 'STK' ? '0' : feld(u.verschnittProzent) || '0',
    plan: u.nachweis,
    planmenge: u.menge,
  }
  return alt ? material.map((m) => (m.key === key ? neu : m)) : [...material, neu]
}
