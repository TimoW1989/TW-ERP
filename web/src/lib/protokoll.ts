// Anzeige des Änderungsprotokolls: Feldnamen lesbar machen, Werte deutsch formatieren.
import type { AenderungFeld } from './api'

const ZEIT = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Europe/Berlin' })

/** ISO-Zeitpunkt als „21.12.26, 14:05“ (Europe/Berlin). */
export function zeitpunkt(iso: string): string {
  const d = new Date(iso)
  return Number.isNaN(d.getTime()) ? iso : ZEIT.format(d)
}

// Eigenschaftsnamen schreiben Umlaute aus; die häufigen Wörter zurück in Deutsch.
const WOERTER: Readonly<Record<string, string>> = {
  Zuschlaege: 'Zuschläge', Saetze: 'Sätze', Ruestzeit: 'Rüstzeit', Stueckzeit: 'Stückzeit', Stueck: 'Stück', Losgroesse: 'Losgröße',
  Uebersteuert: 'übersteuert', Je: 'je', Prozent: '%', Euro: '€', Fuer: 'für', Gesperrt: 'gesperrt',
  Ueberbuchungsgrund: 'Grund Überverbrauch',
}

/** „Zuschlaege.GewinnProzent“ → „Zuschläge · Gewinn %“, „Arbeitsgang 0010.RuestzeitMin“ → „Arbeitsgang 0010 · Rüstzeit Min“. */
export function feldname(feld: string): string {
  return feld
    .split('.')
    .map((teil) => teil.replace(/([a-zäöü0-9])([A-ZÄÖÜ])/g, '$1 $2').split(' ').map((w) => WOERTER[w] ?? w).join(' '))
    .join(' · ')
}

/** Wert einer Feldänderung: Zahlen mit Komma, ohne Wert (Details, Passwort) „geändert“, leer „–“. */
export function protokollwert(f: AenderungFeld, seite: 'alt' | 'neu'): string {
  if (f.alt === null && f.neu === null) return seite === 'neu' ? 'geändert' : ''
  const wert = f[seite]
  if (wert === null || wert === '') return '–'
  if (f.feld === 'Saetze') return saetzeText(wert)
  return /^-?\d+(\.\d+)?$/.test(wert) ? wert.replace('.', ',') : wert
}

/** Übersteuerte Sätze der Kalkulation (JSON) lesbar: „Zeile 120: 13,5 · Zeile 100: 7“, keine = „aus dem Schema“. */
function saetzeText(json: string): string {
  try {
    const liste = JSON.parse(json) as unknown
    if (!Array.isArray(liste)) return json
    const teile = liste.map((x) => (x && typeof x === 'object' && 'zeile' in x && 'wert' in x ? `Zeile ${String(x.zeile)}: ${String(x.wert).replace('.', ',')}` : null))
    if (teile.some((t) => t === null)) return json
    return teile.length === 0 ? 'aus dem Schema' : teile.join(' · ')
  } catch {
    return json
  }
}
