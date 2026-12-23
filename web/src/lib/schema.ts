// Kalkulationsschema als Daten (KS01–KS03): Texte der Bausteine, Formularzeilen wie eingegeben, Umwandlung in die
// Schemazeilen des Servers und Prüfmeldungen je Feld. Die fachliche Prüfung (Zyklen, Kostenarten, Rollen) macht der Server.
import type { Festbetragsbezug, Kostenart, Schemafehler, Schemarolle, Schemastatus, Schemazeilenvorgabe, Zeilentyp } from './api'
import { formatNumber, parseNumber, zahlmeldung } from './format'

export const ZEILENTYP_TEXT: Readonly<Record<Zeilentyp, string>> = {
  Kostenart: 'Kostenart',
  ZuschlagVomHundert: 'Zuschlag vom Hundert',
  ZuschlagImHundert: 'Zuschlag im Hundert',
  Summe: 'Summe',
  Festbetrag: 'Festbetrag',
  EinmalkostenSeparat: 'Einmalkosten separat',
}
export const ZEILENTYPEN = Object.keys(ZEILENTYP_TEXT) as Zeilentyp[]

/** Gesamtkostenarten Rüsten/Laufen oder ihre Teile Maschine, Lohn, Energie (für Gemeinkosten auf Lohn). */
export const KOSTENART_TEXT: Readonly<Record<Kostenart, string>> = {
  Material: 'Material',
  Ruesten: 'Rüsten',
  RuestenMaschine: 'Rüsten Maschine',
  RuestenLohn: 'Rüsten Lohn',
  RuestenEnergie: 'Rüsten Energie',
  Laufen: 'Laufen',
  LaufenMaschine: 'Laufen Maschine',
  LaufenLohn: 'Laufen Lohn',
  LaufenEnergie: 'Laufen Energie',
  Verbrauch: 'Verbrauchsmaterial',
  EinmalkostenUmgelegt: 'Einmalkosten umgelegt',
  Fremdleistung: 'Fremdleistung',
}
/** Rüsten und Laufen gesamt und ihre Teile; beides rechnet gleich, nur die Teile erlauben eigene Zeilen (Gemeinkosten auf Lohn). */
const TEILE: Readonly<Partial<Record<Kostenart, readonly Kostenart[]>>> = {
  Ruesten: ['RuestenMaschine', 'RuestenLohn', 'RuestenEnergie'],
  Laufen: ['LaufenMaschine', 'LaufenLohn', 'LaufenEnergie'],
}
const TEILARTEN = new Set(Object.values(TEILE).flat())
const ALLE_KOSTENARTEN = Object.keys(KOSTENART_TEXT) as Kostenart[]

/** Kostenarten zur Wahl: Rüsten und Laufen entweder gesamt oder geteilt in Maschine, Lohn und Energie. */
export const kostenartenZurWahl = (geteilt: boolean): Kostenart[] => ALLE_KOSTENARTEN.filter((k) => (geteilt ? !(k in TEILE) : !TEILARTEN.has(k)))

/** Verwendet das Schema Teile von Rüsten oder Laufen? */
export const istGeteilt = (zeilen: readonly { kostenarten: readonly Kostenart[] }[]) => zeilen.some((z) => z.kostenarten.some((k) => TEILARTEN.has(k)))

/** „Rüsten/Laufen teilen“ einschalten: Rüsten und Laufen durch ihre drei Teile ersetzen. */
export const teileKostenarten = (zeilen: readonly SchemaZeileFormular[]): SchemaZeileFormular[] =>
  zeilen.map((z) => (z.kostenarten.some((k) => k in TEILE) ? { ...z, kostenarten: [...new Set(z.kostenarten.flatMap((k) => TEILE[k] ?? [k]))] } : z))

/**
 * Ausschalten: je drei vollständige Teile einer Zeile wieder zu Rüsten bzw. Laufen. null, wenn eine Zeile nur einen Teil nennt – dann
 * hat die Teilung eine Wirkung, und Zusammenfassen würde das Schema ändern.
 */
export function fasseKostenartenZusammen(zeilen: readonly SchemaZeileFormular[]): SchemaZeileFormular[] | null {
  const neu: SchemaZeileFormular[] = []
  for (const z of zeilen) {
    let kostenarten = z.kostenarten
    for (const [gesamt, teile] of Object.entries(TEILE) as [Kostenart, readonly Kostenart[]][]) {
      const da = teile.filter((t) => kostenarten.includes(t)).length
      if (da === 0) continue
      if (da < teile.length) return null
      kostenarten = [...kostenarten.filter((k) => !teile.includes(k) && k !== gesamt), gesamt]
    }
    neu.push(kostenarten === z.kostenarten ? z : { ...z, kostenarten })
  }
  return neu
}

export const ROLLE_TEXT: Readonly<Record<Schemarolle, string>> = {
  Keine: '–',
  Materialkosten: 'Materialkosten',
  Fertigungskosten: 'Fertigungskosten',
  Herstellkosten: 'Herstellkosten',
  Selbstkosten: 'Selbstkosten',
  Verkaufspreis: 'Verkaufspreis',
}
export const ROLLEN = Object.keys(ROLLE_TEXT) as Schemarolle[]

export const BEZUG_TEXT: Readonly<Record<Festbetragsbezug, string>> = { JeStueck: 'je Stück', JeLos: 'je Los', JeStaffelmenge: 'je Staffelmenge' }
export const STATUS_TEXT: Readonly<Record<Schemastatus, string>> = { Entwurf: 'Entwurf', Aktiv: 'Aktiv', Abgeloest: 'Abgelöst' }

/** Zeilenarten mit Satz (Prozent) bzw. Betrag (€). */
export const mitSatz = (typ: Zeilentyp) => typ === 'ZuschlagVomHundert' || typ === 'ZuschlagImHundert' || typ === 'EinmalkostenSeparat'
export const mitBasis = (typ: Zeilentyp) => typ === 'ZuschlagVomHundert' || typ === 'ZuschlagImHundert' || typ === 'Summe'

export interface SchemaZeileFormular {
  key: number
  nummer: string
  bezeichnung: string
  typ: Zeilentyp
  kostenarten: Kostenart[]
  /** Basiszeilen wie eingegeben: „10, 20“ oder „10 20“. */
  basis: string
  /** Satz in % bzw. bei Festbeträgen Betrag in €. */
  satz: string
  rolle: Schemarolle
  zwischensumme: boolean
  uebersteuerbar: boolean
  bezug: Festbetragsbezug
  imAngebotAusweisen: boolean
}

let naechsterKey = 1
const zahl = (n: number | undefined) => (n == null ? '' : formatNumber(n, 10).replace(/,?0+$/, ''))

export function zeileAusVorgabe(z: Schemazeilenvorgabe): SchemaZeileFormular {
  return {
    key: naechsterKey++,
    nummer: z.nummer,
    bezeichnung: z.bezeichnung,
    typ: z.typ,
    kostenarten: [...z.kostenarten],
    basis: z.basis.join(', '),
    satz: zahl(z.typ === 'Festbetrag' ? z.betragEuro : z.satzProzent),
    rolle: z.rolle,
    zwischensumme: z.zwischensumme,
    uebersteuerbar: z.uebersteuerbar,
    bezug: z.bezug,
    imAngebotAusweisen: z.imAngebotAusweisen,
  }
}

/** Neue Zeile hinter der höchsten Nummer (Zehnerschritt). */
export function neueZeile(zeilen: readonly SchemaZeileFormular[], typ: Zeilentyp = 'ZuschlagVomHundert'): SchemaZeileFormular {
  const max = zeilen.reduce((m, z) => Math.max(m, Number.parseInt(z.nummer, 10) || 0), 0)
  return {
    key: naechsterKey++,
    nummer: String(Math.floor(max / 10) * 10 + 10),
    bezeichnung: '',
    typ,
    kostenarten: [],
    basis: '',
    satz: mitSatz(typ) || typ === 'Festbetrag' ? '0' : '',
    rolle: 'Keine',
    zwischensumme: typ === 'Summe',
    uebersteuerbar: false,
    bezug: 'JeStaffelmenge',
    imAngebotAusweisen: false,
  }
}

/** Zeile um eine Position nach oben (-1) oder unten (+1) verschieben; Reihenfolge ist Rechenreihenfolge. */
export function verschiebe<T>(zeilen: readonly T[], index: number, richtung: -1 | 1): T[] {
  const ziel = index + richtung
  if (ziel < 0 || ziel >= zeilen.length) return [...zeilen]
  const neu = [...zeilen]
  const [z] = neu.splice(index, 1)
  if (z !== undefined) neu.splice(ziel, 0, z)
  return neu
}

/** Art wechseln: Felder, die die neue Art nicht hat, leeren (Kostenarten, Basis, Satz). */
export function setzeTyp(z: SchemaZeileFormular, typ: Zeilentyp): SchemaZeileFormular {
  return {
    ...z,
    typ,
    kostenarten: typ === 'Kostenart' ? z.kostenarten : [],
    basis: mitBasis(typ) ? z.basis : '',
    satz: mitSatz(typ) || typ === 'Festbetrag' ? (z.satz || '0') : '',
    zwischensumme: typ === 'Summe' ? z.zwischensumme : false,
    uebersteuerbar: mitSatz(typ) || typ === 'Festbetrag' ? z.uebersteuerbar : false,
  }
}

export const feldSchluessel = (i: number, feld: string) => `zeilen[${i}].${feld}`

/**
 * Formularzeilen → Schemazeilen. Zahlen werden hier geprüft (Meldung am Feld, Schlüssel wie beim Server
 * „zeilen[2].satzProzent“); ohne Satzrecht (satz leer, kein Recht) bleibt der Satz weg.
 */
export function zeilenZuVorgaben(zeilen: readonly SchemaZeileFormular[]): { zeilen: Schemazeilenvorgabe[]; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const vorgaben = zeilen.map((z, i): Schemazeilenvorgabe => {
    const fest = z.typ === 'Festbetrag'
    let wert = 0
    if (mitSatz(z.typ) || fest) {
      const schluessel = feldSchluessel(i, fest ? 'betragEuro' : 'satzProzent')
      wert = z.satz.trim() ? parseNumber(z.satz) : 0
      if (Number.isNaN(wert)) {
        fehler[schluessel] = `Zeile ${z.nummer || i + 1}: ${zahlmeldung(z.satz, `${fest ? 'Betrag' : 'Satz'} ist keine Zahl.`)}`
        wert = 0
      }
    }
    return {
      nummer: z.nummer.trim(),
      bezeichnung: z.bezeichnung.trim(),
      typ: z.typ,
      kostenarten: z.typ === 'Kostenart' ? z.kostenarten : [],
      basis: mitBasis(z.typ) ? z.basis.split(/[\s,;]+/).map((b) => b.trim()).filter(Boolean) : [],
      satzProzent: fest ? 0 : wert,
      rolle: z.rolle,
      zwischensumme: z.zwischensumme,
      uebersteuerbar: z.uebersteuerbar,
      betragEuro: fest ? wert : 0,
      bezug: z.bezug,
      imAngebotAusweisen: z.imAngebotAusweisen,
    }
  })
  return { zeilen: vorgaben, fehler }
}

/** Prüfmeldungen je Feld; mehrere Meldungen am selben Feld hintereinander. Ohne Feld („zeilen“) unter „zeilen“. */
export function fehlerJeFeld(fehler: readonly Schemafehler[]): Record<string, string> {
  const je: Record<string, string> = {}
  for (const f of fehler) je[f.feld] = je[f.feld] ? `${je[f.feld]} ${f.meldung}` : f.meldung
  return je
}

/** Meldungen einer Zeile (alle Felder „zeilen[i]…“) für die Zeilenanzeige. */
export const zeilenfehler = (je: Readonly<Record<string, string>>, i: number) =>
  Object.entries(je).filter(([k]) => k === `zeilen[${i}]` || k.startsWith(`zeilen[${i}].`)).map(([, v]) => v)

/** Rolle und Optionen einer Zeile als Text, damit man sie auch zugeklappt sieht; leer = keine Besonderheit. */
export const zeilenmerkmale = (z: SchemaZeileFormular): string[] =>
  [z.rolle === 'Keine' ? null : ROLLE_TEXT[z.rolle], z.zwischensumme && z.rolle === 'Keine' ? 'Zwischensumme' : null, z.uebersteuerbar ? 'übersteuerbar' : null].filter((t) => t !== null)
