// Formular „Arbeitsplatz“: Texte im deutschen Zahlenformat ↔ ArbeitsplatzEingabe der API.
// Die Feldnamen sind die JSON-Felder der API, damit Feldfehler des Servers (errors) direkt zuordenbar sind.
import type { Arbeitsplatz, ArbeitsplatzEingabe } from './api'
import { formatNumber, parseNumber, zahlmeldung } from './format'

export interface ArbeitsplatzFormular {
  nummer: string
  bezeichnung: string
  gruppeId: string
  kostenstelle: string
  maschinenstundensatzEuro: string
  lohnstundensatzEuro: string
  plaetze: string
  nutzungsgradProzent: string
  schichtmodellId: string
  /** Maschinendaten für die Detailkalkulation; leer = keine Begrenzung bzw. Vorgabe. */
  drehzahlMax: string
  antriebsleistungKw: string
  werkzeugwechselS: string
  /** Größter Vorschub, Verfahrwege und Vakuumplatte (Fräsen, Bohren); leer = keine Prüfung. */
  vorschubMaxMmMin: string
  verfahrwegXMm: string
  verfahrwegYMm: string
  verfahrwegZMm: string
  vakuumLaengeMm: string
  vakuumBreiteMm: string
  /** Grenzen der Plattensäge und größter Span beim Hobeln für den Verschnittplan (KA31); leer = keine Prüfung. */
  saegeSchnittlaengeMm: string
  saegeSchnitthoeheMm: string
  saegeAnschlagMm: string
  saegeTeilMinMm: string
  saegeSchnittstufen: string
  saegePlattenmasseKg: string
  saegeKlemmrandMm: string
  hobelSpanMm: string
  /** Plattenpresse: Etagen und Bereich der Rohdicke; leer = nicht gepflegt. */
  pressEtagen: string
  pressDickeVonMm: string
  pressDickeBisMm: string
  /** Vorgaben für die Detailkalkulation; leer = Standard. */
  verteilzeitProzent: string
  grundruestzeitMin: string
  ruestzeitJeWerkzeugMin: string
  werkstueckwechselS: string
  nebenzeitJeSchnittS: string
  kalibrierfaktor: string
  /** Kalkulation rechnet die Energie getrennt vom Maschinenstundensatz. */
  energieGetrennt: boolean
  /** Eigene Technologien, erste = Haupttechnologie; leer = Vorgabe der Gruppe. */
  technologien: string[]
}

/** Vorgabefelder (gleiche Namen in Formular und API). */
export const vorgabefelder = ['verteilzeitProzent', 'grundruestzeitMin', 'ruestzeitJeWerkzeugMin', 'werkstueckwechselS', 'nebenzeitJeSchnittS', 'kalibrierfaktor'] as const
/** Arbeitsraumfelder (ganze Zahlen), gleiche Namen in Formular und API. */
export const arbeitsraumfelder = ['vorschubMaxMmMin', 'verfahrwegXMm', 'verfahrwegYMm', 'verfahrwegZMm', 'vakuumLaengeMm', 'vakuumBreiteMm'] as const
/** Grenzen der Plattensäge (ganze Zahlen), gleiche Namen in Formular und API. */
export const saegefelder = ['saegeSchnittlaengeMm', 'saegeSchnitthoeheMm', 'saegeAnschlagMm', 'saegeTeilMinMm', 'saegeSchnittstufen', 'saegePlattenmasseKg', 'saegeKlemmrandMm'] as const
type Arbeitsraumfeld = (typeof arbeitsraumfelder)[number] | (typeof saegefelder)[number] | 'pressEtagen'
/** Alle Felder für ganze Zahlen, die leer bleiben dürfen. */
const ganzeFelder: readonly Arbeitsraumfeld[] = [...arbeitsraumfelder, ...saegefelder, 'pressEtagen']
const ARBEITSRAUM_NAME: Readonly<Record<Arbeitsraumfeld, string>> = {
  vorschubMaxMmMin: 'Der größte Vorschub',
  verfahrwegXMm: 'Der Verfahrweg X',
  verfahrwegYMm: 'Der Verfahrweg Y',
  verfahrwegZMm: 'Der Verfahrweg Z',
  vakuumLaengeMm: 'Die Länge der Vakuumplatte',
  vakuumBreiteMm: 'Die Breite der Vakuumplatte',
  saegeSchnittlaengeMm: 'Der längste Schnitt',
  saegeSchnitthoeheMm: 'Die dickste Platte',
  saegeAnschlagMm: 'Das größte Anschlagmaß',
  saegeTeilMinMm: 'Das schmalste Teil',
  saegeSchnittstufen: 'Die Zahl der Schnittstufen',
  saegePlattenmasseKg: 'Die schwerste Platte',
  saegeKlemmrandMm: 'Der Klemmrand',
  pressEtagen: 'Die Zahl der Etagen',
}
type Vorgabefeld = (typeof vorgabefelder)[number]

/** Zahl ohne unnötige Nachkommanullen („12“, „1,5“, „1,05“); leer bei null. */
const optional = (n: number | null | undefined) => (n === null || n === undefined ? '' : formatNumber(n, 2).replace(/,?0+$/, ''))

export type Feldfehler = Partial<Record<keyof ArbeitsplatzFormular, string>>

/** Vorbelegung für einen neuen Arbeitsplatz: ein Platz, 85 % Nutzungsgrad. */
export function leeresFormular(schichtmodellId = ''): ArbeitsplatzFormular {
  return {
    nummer: '',
    bezeichnung: '',
    gruppeId: '',
    kostenstelle: '',
    maschinenstundensatzEuro: '',
    lohnstundensatzEuro: '',
    plaetze: '1',
    nutzungsgradProzent: '85',
    schichtmodellId,
    drehzahlMax: '',
    antriebsleistungKw: '',
    werkzeugwechselS: '',
    vorschubMaxMmMin: '',
    verfahrwegXMm: '',
    verfahrwegYMm: '',
    verfahrwegZMm: '',
    vakuumLaengeMm: '',
    vakuumBreiteMm: '',
    saegeSchnittlaengeMm: '',
    saegeSchnitthoeheMm: '',
    saegeAnschlagMm: '',
    saegeTeilMinMm: '',
    saegeSchnittstufen: '',
    saegePlattenmasseKg: '',
    saegeKlemmrandMm: '',
    hobelSpanMm: '',
    pressEtagen: '',
    pressDickeVonMm: '',
    pressDickeBisMm: '',
    verteilzeitProzent: '',
    grundruestzeitMin: '',
    ruestzeitJeWerkzeugMin: '',
    werkstueckwechselS: '',
    nebenzeitJeSchnittS: '',
    kalibrierfaktor: '',
    energieGetrennt: false,
    technologien: [],
  }
}

export function formularAus(a: Arbeitsplatz): ArbeitsplatzFormular {
  return {
    nummer: a.nummer,
    bezeichnung: a.bezeichnung,
    gruppeId: a.gruppeId,
    // Ohne ressourcen.saetze.sehen fehlen Kostenstelle und Sätze; der Server behält sie beim Sichern.
    kostenstelle: a.kostenstelle ?? '',
    maschinenstundensatzEuro: a.maschinenstundensatzEuro === undefined ? '' : formatNumber(a.maschinenstundensatzEuro),
    lohnstundensatzEuro: a.lohnstundensatzEuro === undefined ? '' : formatNumber(a.lohnstundensatzEuro),
    plaetze: formatNumber(a.plaetze, 0),
    nutzungsgradProzent: formatNumber(a.nutzungsgradProzent, a.nutzungsgradProzent % 1 === 0 ? 0 : 1),
    schichtmodellId: a.schichtmodellId,
    drehzahlMax: a.drehzahlMax === null || a.drehzahlMax === undefined ? '' : formatNumber(a.drehzahlMax, 0),
    antriebsleistungKw: a.antriebsleistungKw === null || a.antriebsleistungKw === undefined ? '' : formatNumber(a.antriebsleistungKw, a.antriebsleistungKw % 1 === 0 ? 0 : 1),
    werkzeugwechselS: a.werkzeugwechselS === null || a.werkzeugwechselS === undefined ? '' : formatNumber(a.werkzeugwechselS, a.werkzeugwechselS % 1 === 0 ? 0 : 1),
    ...(Object.fromEntries(vorgabefelder.map((k) => [k, optional(a[k])])) as Record<Vorgabefeld, string>),
    ...(Object.fromEntries(ganzeFelder.map((k) => [k, a[k] === null || a[k] === undefined ? '' : formatNumber(a[k], 0)])) as Record<Arbeitsraumfeld, string>),
    hobelSpanMm: optional(a.hobelSpanMm),
    pressDickeVonMm: optional(a.pressDickeVonMm),
    pressDickeBisMm: optional(a.pressDickeBisMm),
    energieGetrennt: a.energieGetrennt ?? false,
    technologien: a.technologienAusGruppe ? [] : a.technologien,
  }
}

/** Vorlage für einen weiteren gleichartigen Arbeitsplatz: alles außer der Nummer. */
export function formularAusVorlage(a: Arbeitsplatz): ArbeitsplatzFormular {
  return { ...formularAus(a), nummer: '' }
}

function zahl(text: string, feld: string, fehler: Feldfehler, key: keyof ArbeitsplatzFormular): number | null {
  if (text.trim() === '') return null // fehlt: meldet der Server mit seiner Regel
  const n = parseNumber(text)
  if (Number.isNaN(n)) {
    fehler[key] = zahlmeldung(text, `${feld} muss eine Zahl sein, z. B. 1.234,56.`)
    return null
  }
  return n
}

/**
 * Formular → Eingabe für POST/PUT. Formfehler (keine Zahl) prüft der Client, alle fachlichen Regeln
 * (Bereiche, Pflichtfelder, eindeutige Nummer) der Server.
 */
export function formularZuEingabe(f: ArbeitsplatzFormular, gesperrt: boolean, version: number): { eingabe: ArbeitsplatzEingabe; fehler: Feldfehler } {
  const fehler: Feldfehler = {}
  const plaetze = zahl(f.plaetze, 'Die Anzahl der Plätze', fehler, 'plaetze')
  if (plaetze !== null && !Number.isInteger(plaetze)) fehler.plaetze = 'Die Anzahl der Plätze muss eine ganze Zahl sein.'
  const drehzahlMax = zahl(f.drehzahlMax, 'Die Höchstdrehzahl', fehler, 'drehzahlMax')
  if (drehzahlMax !== null && !Number.isInteger(drehzahlMax)) fehler.drehzahlMax = 'Die Höchstdrehzahl muss eine ganze Zahl sein.'
  const raum = Object.fromEntries(ganzeFelder.map((k) => {
    const n = zahl(f[k], ARBEITSRAUM_NAME[k], fehler, k)
    if (n !== null && !Number.isInteger(n)) fehler[k] = `${ARBEITSRAUM_NAME[k]} muss eine ganze Zahl sein.`
    return [k, n]
  })) as Record<Arbeitsraumfeld, number | null>
  const eingabe: ArbeitsplatzEingabe = {
    nummer: f.nummer.trim(),
    bezeichnung: f.bezeichnung.trim(),
    gruppeId: f.gruppeId || null,
    kostenstelle: f.kostenstelle.trim(),
    maschinenstundensatzEuro: zahl(f.maschinenstundensatzEuro, 'Der Maschinenstundensatz', fehler, 'maschinenstundensatzEuro'),
    lohnstundensatzEuro: zahl(f.lohnstundensatzEuro, 'Der Lohnstundensatz', fehler, 'lohnstundensatzEuro'),
    plaetze,
    nutzungsgradProzent: zahl(f.nutzungsgradProzent, 'Der Nutzungsgrad', fehler, 'nutzungsgradProzent'),
    schichtmodellId: f.schichtmodellId || null,
    drehzahlMax,
    antriebsleistungKw: zahl(f.antriebsleistungKw, 'Die Antriebsleistung', fehler, 'antriebsleistungKw'),
    werkzeugwechselS: zahl(f.werkzeugwechselS, 'Die Werkzeugwechselzeit', fehler, 'werkzeugwechselS'),
    verteilzeitProzent: zahl(f.verteilzeitProzent, 'Der Verteilzeitzuschlag', fehler, 'verteilzeitProzent'),
    grundruestzeitMin: zahl(f.grundruestzeitMin, 'Das Grundrüsten', fehler, 'grundruestzeitMin'),
    ruestzeitJeWerkzeugMin: zahl(f.ruestzeitJeWerkzeugMin, 'Das Rüsten je Werkzeug', fehler, 'ruestzeitJeWerkzeugMin'),
    werkstueckwechselS: zahl(f.werkstueckwechselS, 'Der Werkstückwechsel', fehler, 'werkstueckwechselS'),
    nebenzeitJeSchnittS: zahl(f.nebenzeitJeSchnittS, 'Die Zeit je Schnitt', fehler, 'nebenzeitJeSchnittS'),
    kalibrierfaktor: zahl(f.kalibrierfaktor, 'Der Kalibrierfaktor', fehler, 'kalibrierfaktor'),
    ...raum,
    hobelSpanMm: zahl(f.hobelSpanMm, 'Der größte Span', fehler, 'hobelSpanMm'),
    pressDickeVonMm: zahl(f.pressDickeVonMm, 'Die dünnste Rohplatte', fehler, 'pressDickeVonMm'),
    pressDickeBisMm: zahl(f.pressDickeBisMm, 'Die dickste Rohplatte', fehler, 'pressDickeBisMm'),
    energieGetrennt: f.energieGetrennt,
    technologien: f.technologien,
    gesperrt,
    version,
  }
  return { eingabe, fehler }
}

/** Gesamtstundensatz aus dem Formular (Maschine + Lohn) oder null, solange eine Angabe keine Zahl ist. */
export function gesamtsatz(f: Pick<ArbeitsplatzFormular, 'maschinenstundensatzEuro' | 'lohnstundensatzEuro'>): number | null {
  const m = parseNumber(f.maschinenstundensatzEuro || '0')
  const l = parseNumber(f.lohnstundensatzEuro || '0')
  return Number.isNaN(m) || Number.isNaN(l) ? null : Math.round((m + l) * 100) / 100
}
